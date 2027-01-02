using System.Numerics;
using static Oracles.SeasonsGlobalFlag;

namespace Oracles;

internal sealed class SeasonsTalkNpcDatabase
{
    private const string Root = SeasonsGameContent.AssetRoot;
    private const int RingBoxGoron = 0x16;
    internal const int SecretGoron = 0x07;
    internal const int GoldenSubrosian = 0x25;
    internal const int SignsSubrosian = 0x26;
    internal const int TradePage = 0x0b, LinkedSecretPage = 0x4c;
    // goron.s routes graphics and scripts by the low nibble, movement by the high nibble.
    internal static int GoronVariant(int subid) => subid & 0x0f;
    internal readonly record struct FamilyPlacement(int Id, int SubId, int Var03, int Y, int X, int Animation);
    private readonly Lookup<(int Side, FamilyVariant Variant), FamilyPlacement> _family = new();
    internal IReadOnlyList<FamilyPlacement> Family(int side, FamilyVariant variant) =>
        _family.ValuesOrEmpty((side, variant));
    private readonly Dictionary<(int Id, int Variant, int State), string> _selectors = [];
    private readonly NpcVisibilityRuleDatabase _visibility = new(Root);
    private readonly Dictionary<(int Id, int Subid), GeneratedTableRow> _visuals = [];
    private readonly Dictionary<(int Id, int Index), string> _animations = [];
    private readonly Dictionary<int, string> _texts = [];
    private static readonly Lazy<Dictionary<string, byte[]>> NativeTables = new(() =>
        Table("native_tables", ["name", "bytes", "source"]).Rows.ToDictionary(row => row.RequiredString(0),
            row =>
            {
                _ = row.RequiredString(2);
                return row.RequiredString(1).Split(',').Select(value => Convert.ToByte(value, 16)).ToArray();
            }));
    private readonly IReadOnlyDictionary<string, IReadOnlyList<CutsceneCommand>> _scripts = CutsceneCommandCatalog.LoadPrograms(Root + "npcs/commands.tsv");

    internal SeasonsTalkNpcDatabase()
    {
        foreach (var row in Table("family_placements", ["side", "stage", "personality", "id", "subid", "var03", "y", "x", "animation"]).Rows)
        {
            var variant = new FamilyVariant(row.UnsignedDecimal(1), row.Decimal(2));
            _family.Add((row.Decimal(0, 0, 1), variant),
                new(row.HexByte(3), row.HexByte(4), row.HexByte(5), row.HexByte(6), row.HexByte(7), row.UnsignedDecimal(8)));
        }
        foreach (var row in Table("texts", ["id", "message-base64", "source"]).Rows)
        { _ = row.RequiredString(2); _texts.Add(row.HexWord(0), row.Base64Utf8(1)); }
        foreach (var command in _scripts.Values.SelectMany(commands => commands))
        {
            var text = command switch
            {
                CutsceneShowTextCommand shown => (shown.TextId, shown.Message),
                CutsceneSetTextIdCommand loaded => (loaded.TextId, loaded.Message),
                _ => (0, string.Empty)
            };
            if (text.Item1 != 0 && !_texts.TryAdd(text.Item1, text.Item2) && _texts[text.Item1] != text.Item2)
                throw new InvalidOperationException($"{command.Source}: conflicting Seasons text TX_{text.Item1:x4}.");
        }
        foreach (var row in Table("selectors", ["id", "variant", "state", "script", "source"]).Rows)
        {
            string script = row.RequiredString(3); _ = row.RequiredString(4);
            if (!_scripts.ContainsKey(script)) throw row.Invalid(3, "an imported Seasons NPC program");
            _selectors.Add((row.HexByte(0), row.HexByte(1), row.UnsignedDecimal(2)), script);
        }
        foreach (var row in Table("visuals", ["id", "subid", "sprite", "tile-base", "palette", "default-animation", "append-sprites", "source-offset", "source", "source-inverted"]).Rows)
            _visuals.Add((row.HexByte(0), row.HexByte(1)), row);
        foreach (var row in Table("animations", ["id", "index", "frames", "source"]).Rows)
        { _ = row.RequiredString(3); _animations.Add((row.HexByte(0), row.HexByte(1)), row.RequiredString(2)); }
    }
    private static GeneratedTable Table(string name, string[] columns) => GeneratedTable.Load(Root + $"npcs/{name}.tsv",
        new($"Seasons NPC {name}", GeneratedTableKeySemantics.Ordered, columns, headerRequired: true));

    internal static bool UsesMiscNpcHandler(int id) => id is SeasonsInteractionId.MrsRuul or SeasonsInteractionId.MrWrite
        or SeasonsInteractionId.MayorsHouseNpc
        or 0x2d or 0x33 or 0x36 or 0x37 or 0x38 or 0x39 or 0x3c or 0x3d or SeasonsInteractionId.TickTock;

    internal static bool Supports(int id, int subid) => id switch
    {
        SeasonsInteractionId.MayorsHouseNpc => subid is 0 or 3,
        SeasonsInteractionId.OldManWithJewel => subid == 0,
        SeasonsInteractionId.OldManWithRupees => subid is >= 0 and <= 7,
        0x2d or 0x37 or 0x3c or 0x3d or 0x36 or 0x38 or 0x39 or 0x80 or 0x8a or 0x8b or 0x42 or 0xc2 => true,
        0x33 => (subid & 0x7f) is 0 or 3,
        SeasonsInteractionId.Subrosian => subid is 0 or >= 2 and <= 0x0f or >= 0x14 and <= SignsSubrosian,
        0x3e => (subid >> 4) <= 3,
        0xb1 => subid is >= 0x10 and <= 0x16,
        0x40 => subid is 7 or 9,
        0x41 or 0xa4 => subid == 0,
        SeasonsInteractionId.Din => subid == 8,
        0x4e => subid == 0x0a,
        SeasonsInteractionId.Mittens or SeasonsInteractionId.MittensOwner => subid is 0 or 1,
        SeasonsInteractionId.Holly or SeasonsInteractionId.Talon or SeasonsInteractionId.Biggoron => subid == 0,
        SeasonsInteractionId.MrsRuul or SeasonsInteractionId.MrWrite => subid == 0,
        SeasonsInteractionId.TickTock => subid == 0x80,
        SeasonsInteractionId.LinkedFountainLady => subid == 0,
        SeasonsInteractionId.LinkedSecretGivers => subid is >= 0 and <= 2,
        SeasonsInteractionId.ZeldaVillagerBc => subid == 4,
        SeasonsInteractionId.Zelda => subid == 9,
        0x27 => subid is >= 0 and <= 2,
        0xe5 => subid is 0 or 1,
        0x8d => subid is >= 0 and <= 3,
        0x2a => subid < 0x0a || subid == 0x0b,
        0x2e or 0x32 or 0xc8 => true,
        SeasonsInteractionId.Goron => GoronVariant(subid) <= 5 || subid is RingBoxGoron or SecretGoron,
        0xb8 => subid is 0 or 1 or 2 or 4,
        0x9d => subid is 1 or 5,
        _ => false
    };

    internal NpcCharacter Create(NativeObjectInstruction source, OracleRoomData room, Color[,] palettes, NpcCharacter? presenter=null,
        int facingAnimationOffset = 0)
    {
        int graphicsSubid = source.Id == SeasonsInteractionId.CompanionScripts ?
            (source.SubId == SeasonsCompanionInteraction.MtCuccoMoosh ? 0 : 1) :
            source.Id == 0x3e ? source.SubId >> 4 :
            source.Id == SeasonsInteractionId.Goron ? GoronVariant(source.SubId) : source.SubId & 0x7f;
        int last = _visuals.Keys.Where(key => key.Id == source.Id).Max(key => key.Subid);
        bool faces = UsesMiscNpcHandler(source.Id) ? (source.SubId & 0x80) == 0 :
            source is { Id: SeasonsInteractionId.Moblin, SubId: 0 or 1 } or { Id: SeasonsInteractionId.LinkedSecretGivers, SubId: 0 } ||
            source is { Id: SeasonsInteractionId.Zelda, SubId: 7 or 9 } or { Id: SeasonsInteractionId.ZeldaVillagerBc, SubId: 4 } ||
            source.Id is SeasonsInteractionId.Mittens or SeasonsInteractionId.HeadSmelter or SeasonsInteractionId.Subrosian or 0x42 or SeasonsInteractionId.Goron or 0x6a or SeasonsInteractionId.DatingRosa or
                SeasonsInteractionId.Ingo or SeasonsInteractionId.Troy or SeasonsInteractionId.Holly or
                SeasonsInteractionId.OldManWithJewel or SeasonsInteractionId.OldManWithRupees or 0x9d or 0xb1 or 0xb8;
        var npc = SeasonsNpcPresentation.CreateActor(_visuals[(source.Id, Math.Min(graphicsSubid, last))], source.Id, source.SubId,
            new(source.X, source.Y), index => Animation(source.Id, index + facingAnimationOffset), palettes, room.Group, room.Id, faces,presenter,
            UsesMiscNpcHandler(source.Id) ? NpcImplementationClassification.OrdinaryGeneric : NpcImplementationClassification.SpecializedNative, source.Var03);
        npc.SetScriptVisible(false);
        npc.SetScriptButtonSensitive(false);
        return npc;
    }
    internal string Animation(int id, int index) => _animations.TryGetValue((id, index), out var animation) ? animation :
        throw new NotSupportedException($"data/seasons/interactionAnimations.s: NPC ${id:x2} has no animation ${index:x2}.");
    internal string Text(int id) => _texts[id];
    internal LinkedSecretDialogue LinkedDialogue(int index)
    {
        // Seasons linkedNpc_calcLowTextIndex uses six consecutive texts per
        // secret. The refusal follows the final message in this table.
        const int firstText = 0x5300, textsPerSecret = 6;
        int offer = firstText + index * textsPerSecret;
        LinkedSecretText At(int offset) => new(offer + offset, Text(offer + offset));
        return new(FirstSeasonsBeganSecret + index, index, Offer: At(0), Refusal: At(4),
            Explanation: At(1), Secret: At(2), Final: At(3), RepeatExplanation: At(5));
    }
    internal IReadOnlyList<CutsceneCommand> Program(string name) => _scripts[name];
    internal IReadOnlyList<CutsceneCommand> Program(int id, int variant, int state) => _scripts[_selectors[(id, variant, state)]];
    internal NpcCharacter CreateMakuActor(NativeObjectInstruction source, OracleRoomData room, Color[,] palettes) =>
        source.Id == 0x22
        ? NpcCharacter.CreateLogicOnly(room.Group, room.Id, source.Id, source.SubId, new(source.X, source.Y), room.AssetRoot)
        : SeasonsNpcPresentation.CreateActor(_visuals[(0x87,0)],source.Id,source.SubId,new(source.X,source.Y),
            index=>Animation(0x87,index),palettes,room.Group,room.Id);
    internal InteractionSparkleVisual TerminalSparkleVisual(int subid)
    {
        var row = _visuals[(InteractionId.Sparkle, subid)];
        if (row.HexWord(7) != 0) throw new InvalidOperationException("Terminal sparkle visual must use its imported source at offset zero.");
        return new(Root, row.RequiredString(2), row.UnsignedDecimal(3), row.UnsignedDecimal(4),
            Animation(InteractionId.Sparkle, row.UnsignedDecimal(5)), row.Boolean01(9));
    }

    internal DungeonInteractionVisual MakuBubbleVisual
    {
        get
        {
            var row=Table("maku_bubble_visual",["sprites","tile-base","palette","animations-base64","source"]).SingleRow();
            return new(Root,"maku-bubble",row.SplitRequired(0,','),row.UnsignedDecimal(1),row.UnsignedDecimal(2),
                _visuals[(0x87,0)].Boolean01(9),row.Base64Utf8(3).Split('\n'));
        }
    }
    internal byte[] NativeTable(string name) => NativeTables.Value[name];

    internal sealed record FurnaceOperands(byte AudienceY, byte Direction, byte Angle, Vector2I Explosion,
        Vector2I Reward, IReadOnlyList<ChangedTileWrite> SetTiles, byte SetSound, IReadOnlyList<ChangedTileWrite> ResetTiles);

    internal FurnaceOperands Furnace => FurnaceData.Value;
    private static readonly Lazy<FurnaceOperands> FurnaceData = new(() =>
    {
        static byte[] Read(string key, int count) =>
            NativeTables.Value.TryGetValue(key, out var values) && values.Length == count ? values :
                throw new InvalidOperationException($"Expected {count} bytes for Seasons $53:$01 {key}.");

        static Vector2I Position(string key)
        {
            var yx = Read(key, 2);
            return new(yx[1], yx[0]);
        }

        static ChangedTileWrite[] Writes(ReadOnlySpan<byte> pairs)
        {
            var writes = new ChangedTileWrite[pairs.Length / 2];
            for (int i = 0; i < writes.Length; i++)
                writes[i] = new(pairs[i * 2], pairs[i * 2 + 1]);
            return writes;
        }

        const int writeBytes = 4 * 2;
        var audience = Read("furnace-audience", 3);
        var set = Read("furnace-set-tiles", writeBytes + 1);
        return new(audience[0], audience[1], audience[2], Position("furnace-explosion"), Position("furnace-reward"),
            Writes(set.AsSpan(0, writeBytes)), set[^1], Writes(Read("furnace-reset-tiles", writeBytes)));
    });

    internal static ReadOnlySpan<byte> HouseLayout(bool repaired) =>
        NativeTables.Value[repaired ? "house-ruined" : "house-destroyed"];

    internal ItemRecord ShopItem(int subId, TreasureDatabase treasures)
    {
        const int savePage = 0xc600, tilePage = 0xd8, pairSize = 2, replacementSize = 4;
        var visual = _visuals[(InteractionId.ShopItem, subId)];
        var positions = NativeTable("shop-price-positions");
        var rewards = NativeTable("shop-rewards");
        var replacement = NativeTable("shop-replacements");
        int pair = subId * pairSize, row = subId * replacementSize;
        if (positions[pair + 1] != tilePage || !visual.Boolean01(9) || visual.HexWord(7) != 0)
            throw new NotSupportedException($"shopItem.s: unsupported price or graphics bank for $47:${subId:x2}.");
        int animation = visual.UnsignedDecimal(5);
        // The native stream owns placement and shopkeeperScript_purchaseItem selects the prompt.
        return new(subId, -1, 0, 0, positions[pair], treasures.RupeeValue(NativeTable("shop-prices")[subId]),
            rewards[pair], rewards[pair + 1], 0, NativeTable("shop-messages")[subId],
            visual.RequiredString(2), visual.UnsignedDecimal(3), visual.UnsignedDecimal(4), animation,
            Animation(InteractionId.ShopItem, animation), savePage | replacement[row], replacement[row + 1],
            replacement[row + 2], unchecked((sbyte)replacement[row + 3]));
    }
    internal DungeonInteractionVisual BubbleVisual
    {
        get
        {
            var row=Table("bubble_visual",["sprite","tile-base","palette","inverted","animations-base64","source"]).SingleRow();
            _=row.RequiredString(5);
            return new(Root,"npc-bubble",[row.RequiredString(0)],row.UnsignedDecimal(1),row.UnsignedDecimal(2),row.Boolean01(3),row.Base64Utf8(4).Split('\n'));
        }
    }

    internal bool ShouldShow(NpcRecord npc, OracleSaveData save, OracleRuntimeState memory) =>
        _visibility.ShouldShow(npc, save, memory);

    internal (bool Visible, IReadOnlyList<CutsceneCommand> Script) Select(NpcRecord npc, OracleSaveData save, OracleRuntimeState memory)
    {
        int id=npc.Id, subid=npc.SubId&0x7f, variant=0, state=0;
        if(id is 0x2d or 0x3c or 0x3d or 0x80 || id==0x37 && subid!=6)
            state=SeasonsNpcStoryState.HoronStage(save,memory);
        else if(id==0x37)state=11;
        else if(id==0x3e)
        {
            variant=npc.SubId>>4;
            state=variant==3?SeasonsNpcStoryState.SunkenStage(save):SeasonsNpcStoryState.HoronStage(save,memory);
        }
        else if(id is 0x2e or 0x36 or 0x39 or 0x8a or 0x8b)state=SeasonsNpcStoryState.SunkenStage(save);
        else if(id is SeasonsInteractionId.MayorsHouseNpc or 0x8d or 0x42 or 0xe5 or 0x33 or 0x32)state=subid;
        else if(id is 0x27 or SeasonsInteractionId.Subrosian or SeasonsInteractionId.Zelda or SeasonsInteractionId.ZeldaVillagerBc or SeasonsInteractionId.OldManWithRupees or 0xb1 or 0xb8)variant=npc.SubId;
        else if(id==0x40 && subid==7)variant=7;
        else if(id==SeasonsInteractionId.Holly)state=memory.ReadField("wWarpDestPos")==0x04?1:0;
        else if(id==0x2a && subid==0x0b)variant=0x0b;
        else if (id == SeasonsInteractionId.Goron)
        {
            variant = GoronVariant(subid);
            state = SeasonsNpcStoryState.BiggoronHealed(save);
        }
        else if(id==0x9d)
            state=subid==5?11:memory.ReadField("wIsLinkedGame")!=0&&save.HasGlobalFlag(ZeldaKidnappedSeen)?12:
                BitOperations.Log2((uint)(save.HasTreasure(TreasureId.Essence)?save.ReadField("wEssencesObtained"):TreasureId.Essence));
        return (ShouldShow(npc,save,memory),_scripts[_selectors[(id,variant,state)]]);
    }
}
