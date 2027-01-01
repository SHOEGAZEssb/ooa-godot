using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Oracles.Importer;

/// <summary>Produces runtime files directly from the two verified vanilla US images.</summary>
internal sealed partial class NativeRomAssets
{
    private const int BankSize = 0x4000;
    private const int BankMask = BankSize - 1;
    private const int RoomsPerGroup = 256;
    private const int WorldGroups = 8;
    private const int GroupedMusicCount = 6;
    private int SpecialObjectOamBank => _ages ? 0x13 : 0x12;
    internal static ReadOnlySpan<int> DelayFrames => [1, 4, 8, 10, 15, 20, 30, 40, 60, 90, 120, 180, 240];
    private readonly byte[] _rom;
    private readonly bool _ages;
    private readonly string _game;
    private readonly Dictionary<string, byte[]> _files;
    private readonly CancellationToken _token;
    private readonly NativeSymbols _symbols;

    private NativeRomAssets(byte[] rom, OracleGame game, Dictionary<string, byte[]> files, CancellationToken token,
        NativeSymbols symbols)
    {
        _rom = rom;
        _ages = game == OracleGame.Ages;
        _game = game.ToString().ToLowerInvariant();
        _files = files;
        _token = token;
        _symbols = symbols;
    }

    internal static Dictionary<string, byte[]> Extract(byte[] images, NativeAssetIndex index, CancellationToken token)
    {
        // the ZIP digest includes every formatted number, including the sign of negative offsets.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            new NativeRomAssets(images[..OfflineImport.RomBytes], OracleGame.Ages, files, token, index.Ages).Read(index);
            new NativeRomAssets(images[OfflineImport.RomBytes..], OracleGame.Seasons, files, token, index.Seasons).Read(index);
            return files;
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    private void Read(NativeAssetIndex index)
    {
        _token.ThrowIfCancellationRequested();
        ReadSound();
        ReadSharedTables();
        ReadLink();
        ReadWorld(index);
        ReadObjectStreams();
        ReadWarps();
        ReadPalettes(index);
        ReadMapAssets();
        ReadMapTables();
        ReadTileTables();
        ReadTerrain();
        ReadDrops();
        ReadDialogue();
        ReadMenuTables(index);
        ReadCollectibles();
        ReadTreasureTables();
        ReadDungeonMaps();
        ReadDungeonPuzzles();
        if (_ages) ReadSelectedPlacements();
        if (_ages) ReadDungeonMechanics();
        ReadDungeonEntries();
        ReadSecretFields();
        ReadGasha();
        ReadMakuAdvice();
        if (_ages) ReadTokay();
        if (_ages) ReadPalaceGuards();
        ReadDungeonRules();
        ReadShops();
        if (_ages) ReadRoomChanges();
        ReadNewGameIntro();
        ReadRicky();
        if (_ages) ReadToggleBlocks();
        if (!_ages) ReadFloodTiles();
        ReadIntro();
        if (!_ages) ReadSeasonsOpening();
        ReadLinkMovement();
        ReadFileAndTerrain();
        if (_ages) ReadPirateShip();
        ReadEntryPolicies();
        ReadMaple();
        ReadSeedTrees();
        ReadCompanions();
        if (_ages) ReadWater();
        ReadStaticObjects();
        ReadTransitionGraphics();
        ReadVisuals(index);
        ReadInteractionGraphicsHeaders();
        // objectGfxHeaderTable's second byte bit7 terminates a multi-header load.
        int objectHeaders = _symbols["objectGfxHeaderTable"];
        int objectHeaderBytes = _symbols["treeGfxHeaderTable"] - objectHeaders;
        if (objectHeaderBytes <= 0 || objectHeaderBytes % 3 != 0 || objectHeaderBytes / 3 > 256)
            throw new InvalidDataException("Invalid native object graphics header table size.");
        Add("metadata/object_graphics_header_ends.bin", Enumerable.Range(0, objectHeaderBytes / 3)
            .Select(headerIndex => (byte)(_rom[objectHeaders + headerIndex * 3 + 1] >> 7)).ToArray());
        // getObjectGfxIndexForEnemy reads the first byte of each enemyData row.
        int enemyData = _symbols["enemyData"];
        Add("metadata/enemy_graphics_headers.bin",
            Enumerable.Range(0, 0x80).Select(id => _rom[enemyData + id * 4]).ToArray());
        // partGetObjectGfxIndex indexes the first byte of the original 8-byte rows.
        int partData = _symbols["partData"];
        // Original partData tables end at $5a in Ages and $53 in Seasons.
        int partCount = _ages ? 0x5b : 0x54;
        Add("metadata/part_graphics_headers.bin",
            Enumerable.Range(0, partCount).Select(id => _rom[partData + id * 8]).ToArray());
        // partLoadGraphicsAndProperties copies row byte 6 into the OAM
        // flags. The graphics header (byte 0) is a separate residency index.
        Add("metadata/part_oam_flags.bin",
            Enumerable.Range(0, partCount).Select(id => _rom[partData + id * 8 + 6]).ToArray());
        // itemGetObjectGfxIndex indexes the first byte of the original 3-byte rows.
        int itemData = _symbols["itemData"];
        Add("metadata/item_graphics_headers.bin",
            Enumerable.Range(0, 0x2b).Select(id => _rom[itemData + id * 3]).ToArray());
        // itemLoadGraphics copies row byte 2 to the actual and backup OAM flags.
        Add("metadata/item_oam_flags.bin",
            Enumerable.Range(0, 0x2b).Select(id => _rom[itemData + id * 3 + 2]).ToArray());
        ReadTables(index);
        ReadScripts();
        const int linkAddress = 0x68000, linkLength = 0x22e0, rodAddress = 0x6af40, rodLength = 0xa0;
        Add("gfx/spr_link.2bpp", _rom.AsSpan(linkAddress, linkLength).ToArray());
        if (!_ages)
        {
            Add("rod/weapon.2bpp", _rom.AsSpan(rodAddress, rodLength).ToArray());
            Add("gfx/spr_magnet_gloves.2bpp", _rom.AsSpan(_symbols["spr_magnet_gloves"], 0x80).ToArray());
        }
        ReadGeneratedSheets();
        foreach (var graphic in index.Graphics)
        {
            if (!graphic.Path.StartsWith(_game + "/", StringComparison.Ordinal)) continue;
            _token.ThrowIfCancellationRequested();
            byte[] data = Path.GetFileName(graphic.Path) switch
            {
                "gfx_font.png" => ReadFont(graphic, 0xe0),
                "gfx_font_jp.png" => ReadFont(graphic, 0),
                _ => ImportGraphics.ExpandGraphics(_rom, graphic.Address, graphic.TileCount, graphic.Mode)
            };
            if (graphic.Columns == 0) _files.Add(graphic.Path, data);
            else
            {
                byte[] png = GeneratedGrayscalePng.EncodeGameBoyTiles(data, graphic.Columns, graphic.Rows,
                    graphic.Interleaved, graphic.Inverted);
                _files.Add(graphic.Path, png);
                _files.Add(graphic.Path + ".bin", png);
            }
        }
    }

    private void ReadInteractionGraphicsHeaders()
    {
        // interactionData.s ends at $e6 in Ages and $e7 in Seasons.
        // getDataForInteraction clamps a subtype at the end of its graphics table.
        int lastId = _ages ? 0xe6 : 0xe7;
        var rows = new StringBuilder("# id\tsubid\theader\toam-flags\n");
        for (int id = 0; id <= lastId; id++)
        {
            (int Header, int OamFlags) previous = (-1, -1);
            for (int subId = 0; subId <= byte.MaxValue; subId++)
            {
                var graphic = InteractionGraphics(id, subId);
                int flags = _rom[graphic.Address + 2] >> 4;
                var entry = (graphic.Graphic, flags);
                if (entry == previous) continue;
                rows.Append($"{id:x2}\t{subId:x2}\t{graphic.Graphic:x2}\t{flags:x2}\n");
                previous = entry;
            }
        }
        Table("metadata/interaction_graphics_headers", rows.ToString());
    }

    private void ReadGeneratedSheets()
    {
        if (_ages)
        {
            WriteAtlas("gfx/spr_item_icons_1.png", 0x64000, 32, 0, true);
            WriteAtlas("gfx/gfx_hud.png", 0xa5363, 32, 1, false);
            WriteAtlas("inventory/gfx_inventory_hud_1.png", 0xa5469, 48, 1, false);
            const string blank = "cutscenes/ending/zero_tile.png";
            byte[] pixels = new byte[8 * 8];
            Array.Fill(pixels, byte.MaxValue);
            WriteImage(blank, GeneratedGrayscalePng.Encode(blank, 8, 8, pixels));
        }
        else
        {
            // animation header $61 intentionally reads two tiles past gfx_animations_3.
            WriteAtlas("gfx/gfx_animations_3.png", 0x62940, 272, 0, false);
        }

        void WriteAtlas(string name, int address, int tiles, int mode, bool sprites) =>
            WriteImage(name, ImportGraphics.EncodeAtlas(name, ImportGraphics.ExpandGraphics(_rom, address, tiles, mode), sprites));

        void WriteImage(string path, byte[] image)
        {
            Add(path, image);
            Add(path + ".bin", image);
        }
    }

    private byte[] ReadFont(NativeAssetIndex.Graphic graphic, int skippedBytes)
    {
        // gfx_font_start omits the first $0e blank glyphs. Both fonts store one bitplane.
        const int rowsPerTile = 8;
        byte[] planes = new byte[graphic.TileCount * rowsPerTile * 2];
        for (int i = 0; i < planes.Length / 2; i++)
            planes[i * 2] = planes[i * 2 + 1] = i < skippedBytes ? byte.MaxValue : _rom[graphic.Address + i - skippedBytes];
        return planes;
    }

    private int Word(int position) => BinaryPrimitives.ReadUInt16LittleEndian(_rom.AsSpan(position));
    private int BigWord(int position) => BinaryPrimitives.ReadUInt16BigEndian(_rom.AsSpan(position));
    private static int Address(int bank, int pointer) => bank * BankSize + (pointer & BankMask);
    private int Pointer(int table, int index) => Address(table / BankSize, Word(table + index * sizeof(ushort)));
    private void Add(string name, byte[] bytes) => _files.Add($"{_game}/{name}", bytes);
    private void Table(string name, string text) => Add(name + ".tsv", Encoding.UTF8.GetBytes(text));

    private void ReadSound()
    {
        const int soundBank = 0x39, bankCount = 6, waveformCount = 0x2e, waveformSize = 16;
        const int frequencyTable = 0x4a22, envelopeWaitTable = 0x4ad0, noiseTable = 0x4d38, waveformTable = 0x4d60;
        const int noteCount = 87, waitCount = 112, vibratoWords = 8, noiseRecords = 13;
        Add("audio/sound_data.bin", _rom.AsSpan(soundBank * BankSize, bankCount * BankSize).ToArray());
        Add("audio/frequencies.bin", _rom.AsSpan(Address(soundBank, frequencyTable), noteCount * sizeof(ushort)).ToArray());
        Add("audio/envelope_delays.bin", _rom.AsSpan(Address(soundBank, envelopeWaitTable),
            waitCount + vibratoWords * sizeof(ushort)).ToArray());
        Add("audio/noise_frequencies.bin", _rom.AsSpan(Address(soundBank, noiseTable), noiseRecords * 3).ToArray());
        byte[] waves = new byte[waveformCount * waveformSize];
        for (int id = 0; id < waveformCount; id++)
            _rom.AsSpan(Pointer(Address(soundBank, waveformTable), id), waveformSize).CopyTo(waves.AsSpan(id * waveformSize));
        Add("audio/waveforms.bin", waves);

        int musicAssignmentGroupTable = _ages ? 0x1095c : 0x1083c;
        byte[] music = new byte[GroupedMusicCount * RoomsPerGroup];
        for (int group = 0; group < GroupedMusicCount; group++)
            _rom.AsSpan(Pointer(musicAssignmentGroupTable, group), RoomsPerGroup).CopyTo(music.AsSpan(group * RoomsPerGroup));
        Add("audio/room_music.bin", music);
        if (!_ages) return;

        // the tested flag, bit number and music IDs are operands in the original handlers.
        const int roomSpecificCodeGroup1 = 0x498b1, ralph = 0x49915, checkPlayRoomMusic = 0x5e4d;
        int entry = roomSpecificCodeGroup1;
        while (_rom[entry] != 0 && _rom[entry + 1] != 7) entry += 2;
        if (_rom[entry] == 0) throw new InvalidDataException("Missing roomSpecificCode7 assignment.");
        Table("audio/conditional_room_music",
            "# group`troom`tmusic`trequired-global-flag`tclear-room-flag-mask`tsource\n" +
            $"1\t{_rom[entry]:x2}\t{_rom[ralph + 13]:x2}\t{_rom[ralph + 1]:x2}\t{BitMask(ralph + 10):x2}\tcode/ages/roomSpecificCode.s:roomSpecificCode7\n");
        Table("audio/room_flag_music",
            "# group`tassigned-music`tflag-group`tflag-room`tclear-flag-mask`tmusic`tsource\n" +
            $"0\t{_rom[checkPlayRoomMusic + 15]:x2}\t0\t{_rom[checkPlayRoomMusic + 25]:x2}\t{BitMask(checkPlayRoomMusic + 28):x2}\t{_rom[checkPlayRoomMusic + 32]:x2}\tcode/bank1.s:checkPlayRoomMusic\n");
    }

    private int BitMask(int instruction) => 1 << ((_rom[instruction] >> 3) & 7);

    private void ReadLink()
    {
        const int modeCount = 0x38, frameRecordSize = 3;
        int animationTable = _ages ? 0x19cb1 : 0x19a21;
        int graphicsTable = _ages ? 0x199b1 : 0x19739;
        int oamTable = _ages ? 0x1a0a7 : 0x19d9e;
        int oamBank = SpecialObjectOamBank;
        int frameCount = _ages ? 256 : 248;
        int bankStart = Pointer(animationTable, 0) & ~BankMask;
        byte[] bank = new byte[BankSize + sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(bank, BankSize);
        _rom.AsSpan(bankStart, BankSize).CopyTo(bank.AsSpan(sizeof(ushort)));
        Add("metadata/link_native_animation.bin", bank);
        string source = $"data/{_game}/specialObjectAnimationData.s";
        var modes = new StringBuilder("# mode\tpointer\tsource\n");
        for (int mode = 0; mode < modeCount; mode++)
        {
            int pointer = Word(animationTable + mode * sizeof(ushort));
            modes.Append($"{mode:x2}\t{pointer:x4}\t{source}:animationData{Pointer(animationTable, mode):x}\n");
        }
        Table("metadata/link_native_animation", modes.ToString());
        var frames = new StringBuilder("# index`tsource-offset`tupload-tiles`toam`tsource\n");
        for (int frame = 0; frame < frameCount; frame++)
        {
            int row = graphicsTable + frame * frameRecordSize;
            int packed = Word(row + 1);
            int parts = Address(oamBank, Word(oamTable + _rom[row] * sizeof(ushort)));
            // spr_link begins at $1a:$4000. The low five bits encode upload size.
            const int sizeMask = 0x1f;
            frames.Append($"{frame:x2}\t{packed & BankMask & ~sizeMask:x4}\t{packed & sizeMask}\t");
            AppendOam(frames, parts);
            frames.Append($"\t{source}:specialObject00GfxPointers/specialObject00OamDataPointers\n");
        }
        Table("metadata/link_native_graphics", frames.ToString());
    }
}
