
namespace Oracles;

/// <summary>
/// Source-derived linkedGameNpcScript records and the shared secret encoder
/// used by NPC dialogue and the normal ending's game-transfer secret.
/// </summary>
public sealed partial class LinkedGameNpcDatabase
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<LinkedGameNpcDatabase>> Packs = new(StringComparer.Ordinal);
    internal static LinkedGameNpcDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<LinkedGameNpcDatabase>(() => new LinkedGameNpcDatabase(root))).Value;

    public string AssetRoot { get; }

    private int GameIdAddress => OracleWramLayout.Shared.Value.Require(OracleAssetPack.GameFor(AssetRoot), "wGameID");
    private const int SecretType = 3;

    private readonly Lazy<Dictionary<(int Group, int Room, int InteractionId, int SubId),
        LinkedGameNpcDatabaseRecord>> _records;
    private readonly byte[] _xorCipher;
    private readonly string[] _secretSymbols;

    internal IReadOnlyList<byte> XorCipher { get; }
    internal IReadOnlyList<string> SecretSymbols { get; }

    public LinkedGameNpcDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        GeneratedTable cipher = GeneratedTable.Load(
            AssetRoot + "objects/linked_secret_cipher.tsv",
            new GeneratedTableSchema(
                "linked-secret XOR cipher",
                GeneratedTableKeySemantics.Unique,
                ["index", "xor"],
                ["index"],
                headerRequired: true));
        var cipherValues = new List<byte>();
        foreach (GeneratedTableRow row in cipher.Rows)
        {
            int index = row.UnsignedDecimal(0);
            if (index != cipherValues.Count)
                throw row.Invalid(0, $"the next contiguous index {cipherValues.Count}");
            cipherValues.Add((byte)row.HexByte(1));
        }
        _xorCipher = cipherValues.ToArray();

        GeneratedTable symbols = GeneratedTable.Load(
            AssetRoot + "objects/linked_secret_symbols.tsv",
            new GeneratedTableSchema(
                "linked-secret symbols",
                GeneratedTableKeySemantics.Unique,
                ["index", "utf8-base64"],
                ["index"],
                headerRequired: true));
        var symbolValues = new List<string>();
        foreach (GeneratedTableRow row in symbols.Rows)
        {
            int index = row.UnsignedDecimal(0);
            if (index != symbolValues.Count)
                throw row.Invalid(0, $"the next contiguous index {symbolValues.Count}");
            string symbol = row.Base64Utf8(1);
            if (symbol.Length == 0)
                throw row.Invalid(1, "one display symbol or text command");
            symbolValues.Add(symbol);
        }
        _secretSymbols = symbolValues.ToArray();

        XorCipher = Array.AsReadOnly(_xorCipher);
        SecretSymbols = Array.AsReadOnly(_secretSymbols);
        _records = new(LoadNpcRecords);
        _ringFields = new(LoadRingFields);
        _ringSpacing = new(LoadRingSpacing);
        if (_secretSymbols.Length != 64 || _xorCipher.Length != 48)
        {
            throw new InvalidOperationException(
                "Linked-secret symbol/cipher tables are incomplete.");
        }
    }

    private Dictionary<(int Group, int Room, int InteractionId, int SubId), LinkedGameNpcDatabaseRecord> LoadNpcRecords()
    {
        // secret encoding needs only the selected pack's cipher and symbols, not its quest NPC catalog.
        var records = new Dictionary<(int, int, int, int), LinkedGameNpcDatabaseRecord>();
        LinkedGameNpcDatabaseRecord Record(int group, int room, int id, int subid) => records[(group, room, id, subid)];
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "objects/linked_game_npcs.tsv",
            new GeneratedTableSchema(
                "linked-game NPC",
                GeneratedTableKeySemantics.Ordered,
                [
                    "group", "room", "id", "subid", "secret-index",
                    "short-secret-index", "began-flag", "has-extra-text",
                    "offer-text-id", "refusal-text-id", "explanation-text-id",
                    "secret-text-id", "final-text-id", "offer-utf8-base64",
                    "refusal-utf8-base64", "explanation-utf8-base64",
                    "secret-utf8-base64", "final-utf8-base64", "source"
                ],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            var record = new LinkedGameNpcDatabaseRecord(
                row.HexByte(0), row.HexByte(1), row.HexByte(2), row.HexByte(3),
                row.HexByte(4), row.HexByte(5), row.HexByte(6),
                row.Boolean01(7),
                row.HexWord(8), row.HexWord(9), row.HexWord(10),
                row.HexWord(11), row.HexWord(12),
                row.Base64Utf8(13), row.Base64Utf8(14), row.Base64Utf8(15),
                row.Base64Utf8(16), row.Base64Utf8(17),
                row.RequiredString(18));
            if (!records.TryAdd(
                    (record.Group, record.Room, record.InteractionId, record.SubId),
                    record))
            {
                throw new InvalidOperationException(
                    $"Duplicate linked-game NPC record in {record.Source}.");
            }
        }

        if (records.Count != 10 ||
            Record(3, 0x5e, AgesInteractionId.Subrosian, 0x03) is not
                {
                    SecretIndex: 0x02,
                    ShortSecretIndex: 0x22,
                    BeganFlag: 0x52,
                    OfferTextId: 0x4d0a,
                    FinalTextId: 0x4d0e,
                    HasExtraText: true
                } ||
            Record(3, 0xf8, AgesInteractionId.OldLady, 5) is not { SecretIndex: 9, ShortSecretIndex: 0x29,
                BeganFlag: 0x59, OfferTextId: 0x4d2d, FinalTextId: 0x4d31, HasExtraText: true } ||
            Record(0, 0x5d, AgesInteractionId.LinkedGameGhini, 0x00) is not
                {
                    SecretIndex: 0x01,
                    ShortSecretIndex: 0x21,
                    BeganFlag: 0x51,
                    OfferTextId: 0x4d05,
                    FinalTextId: 0x4d09,
                    HasExtraText: true
                } ||
            Record(0, 0x83, AgesInteractionId.GreatFairy, 0x00) is not
                {
                    SecretIndex: 0x06,
                    ShortSecretIndex: 0x26,
                    BeganFlag: 0x56,
                    OfferTextId: 0x4d1e,
                    FinalTextId: 0x4d22,
                    HasExtraText: true
                } || Record(2,0xf6,AgesInteractionId.Goron,0x0f) is not {SecretIndex:8,ShortSecretIndex:0x28,BeganFlag:0x58,
                    OfferTextId:0x4d28,FinalTextId:0x4d2c,HasExtraText:false} ||
            Record(1,0x96,AgesInteractionId.FemaleVillager,0x06) is not
                {SecretIndex:0x05,ShortSecretIndex:0x25,BeganFlag:0x55,
                    OfferTextId:0x4d19,FinalTextId:0x4d1d,HasExtraText:false} ||
            Record(0,0x78,AgesInteractionId.OldLady,0x04) is not
                {SecretIndex:0x00,ShortSecretIndex:0x20,BeganFlag:0x50,
                    OfferTextId:0x4d00,FinalTextId:0x4d04,HasExtraText:true} ||
            Record(0,0xa0,AgesInteractionId.MasterDiver,0x00) is not
                {SecretIndex:0x03,ShortSecretIndex:0x23,BeganFlag:0x53,
                    OfferTextId:0x4d0f,FinalTextId:0x4d13,HasExtraText:false} ||
            Record(1,0x2d,AgesInteractionId.Subrosian,0x04) is not
                {SecretIndex:0x04,ShortSecretIndex:0x24,BeganFlag:0x54,
                    OfferTextId:0x4d14,FinalTextId:0x4d18,HasExtraText:false} ||
            Record(1,0x90,0xd6,0x00) is not
                {SecretIndex:0x07,ShortSecretIndex:0x27,BeganFlag:0x57,
                    OfferTextId:0x4d23,FinalTextId:0x4d27,HasExtraText:false})
        {
            throw new InvalidOperationException(
                "Linked-game NPC source records are incomplete.");
        }
        foreach (LinkedGameNpcDatabaseRecord record in records.Values)
        {
            if (record.ShortSecretIndex != 0x20 + record.SecretIndex ||
                !record.SecretMessage.Contains(
                    "\\secret1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Malformed linked-game NPC record from {record.Source}.");
            }
        }
        return records;
    }

    internal bool TryGet(
        NpcRecord npc,
        out LinkedGameNpcDatabaseRecord record) =>
        _records.Value.TryGetValue(
            (npc.Group, npc.Room, npc.Id, npc.SubId), out record);

    internal LinkedGameNpcDatabaseRecord Get(
        int group,
        int room,
        int interactionId,
        int subId)
    {
        if (_records.Value.TryGetValue(
                (group, room, interactionId, subId), out var record))
        {
            return record;
        }
        throw new KeyNotFoundException(
            $"No linked-game NPC record for " +
            $"{group:x1}:{room:x2} ${interactionId:x2}:${subId:x2}.");
    }

    // Both linkedNpc_generateSecret helpers publish the flag before writing
    // wShortSecretIndex. Return secrets use GenerateSecret directly.
    internal string BeginSecret(LinkedSecretDialogue dialogue, OracleSaveData save)
    {
        save.SetGlobalFlag(dialogue.BeganFlag);
        return GenerateSecret(dialogue.ShortSecretIndex, save);
    }

    internal string GenerateSecret(int shortSecretIndex, OracleSaveData save)
    {
        byte[] values = GenerateSecretValues(shortSecretIndex, save);
        var result = new System.Text.StringBuilder();
        foreach (byte value in values)
            result.Append(_secretSymbols[value]);
        return result.ToString();
    }

    internal byte[] GenerateSecretValues(
        LinkedGameNpcDatabaseRecord record,
        OracleSaveData save) => GenerateSecretValues(record.ShortSecretIndex, save);

    internal byte[] GenerateSecretValues(int shortSecretIndex, OracleSaveData save)
    {
        if ((uint)shortSecretIndex >= 64) throw new ArgumentOutOfRangeException(nameof(shortSecretIndex));
        EnsureGameId(save);
        int gameIdLow = save.ReadField("wGameID");
        int gameIdHigh = save.ReadField("wGameID", 1) & 0x7f;
        save.WriteField(
            "wShortSecretIndex", (byte)shortSecretIndex);

        int sum = (gameIdLow + gameIdHigh) & 0xff;
        int swappedHighNibble = (shortSecretIndex >> 4) & 0x0f;
        int lowBitOffset = (shortSecretIndex & 1) << 2;
        int cipherIndex =
            ((sum + swappedHighNibble) ^ lowBitOffset) & 0x07;

        byte[] buffer = new byte[20];
        InsertBits(buffer, cipherIndex, 3);
        InsertBits(buffer, SecretType, 2);
        InsertBits(buffer, gameIdLow, 8);
        InsertBits(buffer, gameIdHigh, 7);
        InsertBits(buffer, shortSecretIndex, 6);
        InsertBits(buffer, 0, 4);

        return FinishSecretValues(buffer,5);
    }

    internal bool ValidateSecret(ReadOnlySpan<byte> symbols, int expectedIndex, OracleSaveData save)
        => TryDecodeShortSecret(symbols, save, out int index) && index == expectedIndex;

    // MENU_SECRET with wSecretInputType=$ff accepts any valid short secret and
    // returns its six-bit wShortSecretIndex to Farore for game/quest dispatch.
    internal bool TryDecodeShortSecret(ReadOnlySpan<byte> symbols,
        OracleSaveData save, out int shortSecretIndex)
    {
        shortSecretIndex = -1;
        if (symbols.Length != 5) return false;
        byte[] buffer = symbols.ToArray();
        foreach (byte symbol in buffer) if (symbol >= 64) return false;
        int offset = ((buffer[0] & 0x38) >> 3) * 4;
        for (int index = 0; index < buffer.Length; index++)
            buffer[index] ^= (byte)(_xorCipher[offset + index] & (index == 0 ? 7 : 63));
        int checksum = buffer[4] & 15;
        buffer[4] &= 0x30;
        int sum = 0;
        foreach (byte value in buffer) sum += value;
        if ((sum & 15) != checksum) return false;
        int bitOffset = 0;
        int ReadBits(int count)
        {
            int value = 0;
            for (int bit = 0; bit < count; bit++, bitOffset++)
                value |= ((buffer[bitOffset / 6] >> (5 - bitOffset % 6)) & 1) << bit;
            return value;
        }
        _ = ReadBits(3);
        if (ReadBits(2) != SecretType) return false;
        int low = ReadBits(8), high = ReadBits(7);
        int decodedIndex = ReadBits(6);
        // bank3.s:verifyUnpackedSecretGameID explicitly accepts GameID $0000.
        if (!((low == 0 && high == 0) ||
            (low == save.ReadField("wGameID") &&
             high == save.ReadField("wGameID", 1)))) return false;
        shortSecretIndex = decodedIndex;
        return true;
    }

    private static void InsertBits(byte[] buffer, int value, int bitCount)
    {
        int source = value & 0xff;
        for (int bit = 0; bit < bitCount; bit++)
        {
            int carry = source & 1;
            source >>= 1;
            for (int index = buffer.Length - 1; index >= 0; index--)
            {
                int previous = buffer[index];
                buffer[index] =
                    (byte)(((previous << 1) | carry) & 0x3f);
                carry = (previous >> 5) & 1;
            }
        }
    }

    private static void EnsureGameId(OracleSaveData save)
    {
        if (save.ReadField("wGameID") != 0 ||
            save.ReadField("wGameID", 1) != 0)
        {
            return;
        }

        byte low = save.ReadField("wPlaytimeCounter");
        byte high =
            (byte)(save.ReadField("wPlaytimeCounter", 1) & 0x7f);
        if (low == 0 && high == 0)
        {
            // the hardware source repeatedly reads R_DIV until nonzero. A
            // monotonic millisecond counter supplies the same intentionally
            // non-deterministic fallback when a synthetic/debug file has no
            // playtime-derived ID yet.
            low = (byte)(Time.GetTicksMsec() & 0xff);
            if (low == 0)
                low = 1;
        }
        save.WriteField("wGameID", low);
        save.WriteField("wGameID", high, 1);
    }
}

/// <summary>Keeps full and short secret indices separate for the placed interaction.</summary>
public readonly record struct LinkedGameNpcDatabaseRecord(
    int Group,
    int Room,
    int InteractionId,
    int SubId,
    int SecretIndex,
    int ShortSecretIndex,
    int BeganFlag,
    bool HasExtraText,
    int OfferTextId,
    int RefusalTextId,
    int ExplanationTextId,
    int SecretTextId,
    int FinalTextId,
    string OfferMessage,
    string RefusalMessage,
    string ExplanationMessage,
    string SecretMessage,
    string FinalMessage,
    string Source)
{
    internal LinkedSecretDialogue Dialogue => new(BeganFlag, ShortSecretIndex,
        new(OfferTextId, OfferMessage), new(RefusalTextId, RefusalMessage),
        new(ExplanationTextId, ExplanationMessage), new(SecretTextId, SecretMessage),
        new(FinalTextId, FinalMessage));
}
