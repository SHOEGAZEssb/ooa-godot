using System.IO;

namespace Oracles;

// original frontend dispatch and graphics/data routines with LCD held off.
// No interrupts, loading latency or serial partner; private VRAM/WRAM/SRAM.
internal sealed class FrontendRom
{
    private readonly ReadOnlyMemory<byte> _rom;
    internal OracleGame Game { get; }
    private readonly int _stubThreadStart, _restartThisThread;
    private readonly byte[] _memory = new byte[0x10000];
    private readonly byte[][] _wram = new byte[8][];
    private readonly byte[][] _vram = [new byte[0x2000], new byte[0x2000]];
    private readonly byte[] _sram = new byte[0x2000];
    private readonly OracleCpu _cpu;
    private readonly Func<int, bool> _stopAtBoundary;
    private int _bank;
    private int _stopAddress = -1;
    private int _stopBank;
    internal bool FileSelectHandoff { get; private set; }
    internal bool GameplayHandoff { get; private set; }
    internal bool StopAtReset { get; set; }
    internal bool ResetHandoff { get; private set; }
    private bool _stopAtInitialization;
    internal bool InitializationHandoff { get; private set; }
    internal int RandomCalls { get; private set; }
    internal int TextGeneration { get; private set; }
    internal bool VramDmaTransfersEnabled { get; set; }
    internal int VramDmaTransfers { get; private set; }
    internal int ObjectGraphicsVBlankRequests { get; private set; }
    internal List<int> Sounds { get; } = [];
    internal byte this[int address] { get => _memory[address]; set => _memory[address] = value; }
    internal int Word(int address) => this[address] | this[address + 1] << 8;
    internal void LoadRoomTileset() => Call(0x3889, 0); // loadTilesetData -> bank $04:$6d7a, then indoor era flags.
    internal void ApplyRoomTileSubstitutions() => Call(0x5fef, 4); // complete applyAllTileSubstitutions, including Jabu and native room dispatch.
    internal void ApplyPollutedWaterTileSubstitutions() => Call(0x6078, 4); // replacePollutionWithWaterIfPollutionFixed, including native replaceTiles scans.
    internal void ApplyJabuTileSubstitutions() => Call(0x61a1, 4); // replaceJabuTilesIfUnderwater, including native replaceTiles scans.
    internal bool CanLinkSurface()
    {
        // bank0.checkLinkCanSurface $3eaf -> bank $12:$78e4, including
        // the native table search, pollution/Jabu selection and bit test.
        byte[] caller = [0xcd, 0xaf, 0x3e, 0x3e, 0, 0xce, 0, 0xea, 0x20, 0xc1, 0xc9];
        for (int index = 0; index < caller.Length; index++) this[0xc100 + index] = caller[index];
        Call(0xc100, 0);
        return this[0xc120] != 0;
    }
    internal byte BankByte(int bank, int address) => _wram[bank][address - 0xd000];
    internal byte VramByte(int bank, int address) => _vram[bank][address - 0x8000];
    internal void SetVramByte(int bank, int address, byte value) => _vram[bank][address - 0x8000] = value;
    private readonly int[] _displayedObjectColors = new int[32];
    internal int DisplayedObjectColor(int palette,int shade)=>_displayedObjectColors[palette*4+shade];
    internal void LatchDisplayedObjectPalettes()
    {
        // VBlank uploads only dirty palettes. paletteThread_stop clears the
        // source masks without another upload, retaining the last faded colors.
        for(int palette=0;palette<8;palette++)if((this[0xffa7]&(1<<palette))!=0)
        for(int shade=0;shade<4;shade++)
        {
            int address=((this[0xffa9]&(1<<palette))!=0?0xdfc0:0xdec0)+palette*8+shade*2;
            _displayedObjectColors[palette*4+shade]=BankByte(2,address)|BankByte(2,address+1)<<8;
        }
        this[0xffa7]=0;
    }
    internal void LoadHudGraphics()
    {
        // GFXH_HUD and PALH_0f load the original HUD tiles, background 0
        // and standard item sprite palettes. LCD remains off in this fixture.
        int loadGfxHeader = Game == OracleGame.Seasons ? 0x0602 : 0x0626;
        int loadPaletteHeader = Game == OracleGame.Seasons ? 0x04e7 : 0x050b;
        byte[] caller = [0x3e, 0x20, 0xcd, (byte)loadGfxHeader, (byte)(loadGfxHeader >> 8),
            0x3e, 0x0f, 0xcd, (byte)loadPaletteHeader, (byte)(loadPaletteHeader >> 8), 0xc9];
        for (int index = 0; index < caller.Length; index++) this[0xc100 + index] = caller[index];
        Call(0xc100, 0);
        this[0xff70] = 0;
    }
    internal void SetBankByte(int bank, int address, byte value) => _wram[bank][address - 0xd000] = value;
    internal byte NameByte(int offset) => _wram[4][0x7a0 + offset];
    internal byte DisplayHearts(int slot) => _wram[4][0x780 + slot * 8 + 2];
    internal byte SavedByte(int slot, int address, bool backup = false) =>
        _sram[(backup ? 0x1000 : 0x10) + slot * 0x550 + address - 0xc5b0];
    internal void SetSavedByte(int slot, int address, byte value, bool backup = false) =>
        _sram[(backup ? 0x1000 : 0x10) + slot * 0x550 + address - 0xc5b0] = value;
    internal void LoadFile(int slot)
    {
        this[0xff9a] = (byte)slot;
        Call(0x09dc, 0); // loadFile -> native verification, recovery, WRAM copy.
    }
    internal void ExecuteSeasonsDanceVisibilityWrite(bool reveal)
    {
        if (Game != OracleGame.Seasons) throw new InvalidOperationException("The Din cutscene is Seasons-specific.");
        // Execute the actual cutscene06Func1/3 prefix through its
        // physical D01a RES/SET7, before unrelated menu graphics reload.
        int entry = reveal ? 0x746a : 0x7348;
        _stopAddress = reveal ? 0x747a : 0x735c;
        _stopBank = 3;
        try { Call(entry, 3); }
        finally { _stopAddress = -1; }
    }

    internal void SelectRoomPackFade()
    {
        // triggerFadeoutTransition writes CUTSCENE_05 before tail-calling
        // the cooperative palette thread. Observe the task-selection
        // boundary, not the scheduler's unrelated stack switching.
        int entry = Game == OracleGame.Ages ? 0x5e06 : 0x5c7d;
        _stopAddress = entry + 5; _stopBank = 1;
        try { Call(entry, 1); }
        finally { _stopAddress = -1; }
    }

    internal void BeginImpaNativeFollowing(int slot, bool completeAnimation = false)
    {
        if (Game != OracleGame.Ages) throw new InvalidOperationException("Impa $31 is an Ages interaction.");
        int page = 0xd0 + slot;
        this[0xffae] = 0x40; this[0xffaf] = (byte)page;
        // Enter the exact prefix of impaSubid0@beginFollowingLink, through
        // interactionIncSubstate, makeActiveObjectFollowLink and both flag
        // setters; the extended follower fixture also executes the actual
        // animation initialization and priority tail.
        byte[] caller = [0x11, 0x40, (byte)page, 0xc3, 0xb8, 0x5b];
        for (int i = 0; i < caller.Length; i++) this[0xc100 + i] = caller[i];
        _stopAddress = completeAnimation ? -1 : 0x5bc4; _stopBank = 8;
        try { Call(0xc100, 8); }
        finally { _stopAddress = -1; }
    }

    internal void AdvanceImpaNativeFollowerAnimation(int slot)
    {
        if (Game != OracleGame.Ages) throw new InvalidOperationException("Impa $31 is an Ages interaction.");
        int page = 0xd0 + slot;
        this[0xffae] = 0x40; this[0xffaf] = (byte)page;
        // The real substate1 applies priority, verifies the room is not
        // the stone trigger, then consumes direction/Y/X animation latches.
        byte[] caller = [0x11, 0x45, (byte)page, 0xc3, 0xdf, 0x5b];
        for (int i = 0; i < caller.Length; i++) this[0xc100 + i] = caller[i];
        Call(0xc100, 8);
    }

    internal void AdvanceMainThreadClock()
    {
        // Both clean US mainThreadStart@mainThread handlers increment the
        // saved four-byte counter and publish wFrameCounter before runGameLogic.
        int entry = Game == OracleGame.Ages ? 0x33a7 : 0x324e;
        _stopAddress = entry + 19; _stopBank = 0;
        try { Call(entry, 0); }
        finally { _stopAddress = -1; }
    }

    internal void ClearCheckpointLiveMemory()
    {
        // bank1.initializeGame's first call clears wOamEnd through $cfff,
        // including wFrameCounter but excluding the serialized file image.
        int entry = Game == OracleGame.Ages ? 0x5976 : 0x57bd;
        _stopAddress = entry + 9; _stopBank = 1;
        try { Call(entry, 1); }
        finally { _stopAddress = -1; }
    }

    internal void InitializeSavedGame()
    {
        this[0xff70] = 0;
        InitializationHandoff = false;
        _stopAtInitialization = true;
        try { Call(Game == OracleGame.Ages ? 0x5976 : 0x57bd, 1); } // bank1.initializeGame, all preceding callers.
        finally { _stopAtInitialization = false; }
    }

    internal void InitializeRoomObjectLoadFlags()
    {
        // initializeGame after loadScreenMusicAndSetRoomPack, before global-flag selection.
        _stopAddress = 0x5a2a; _stopBank = 1;
        try { Call(0x5a22, 1); }
        finally { _stopAddress = -1; }
    }

    internal void CompleteRoomObjectLoadFlags()
    {
        // cutscene00 after updateAllObjects/tree graphics, before clearing enabled-$02 objects.
        _stopAddress = 0x5b48; _stopBank = 1;
        try { Call(0x5b2f, 1); }
        finally { _stopAddress = -1; }
    }

    internal void UpdateSpecialObjectPrelude()
    {
        // bank5.updateSpecialObjects $4000 through updateGameKeysPressed
        // $40b3. Execute native ID, Mermaid/underwater and signal writes;
        // the fixture supplies host keys instead of reading the joypad.
        _stopAddress = 0x40b3; _stopBank = 5;
        try { Call(0x4000, 5); }
        finally { _stopAddress = -1; }
    }

    internal void AdvanceToggleCutscene()
    {
        // execute cutscene02's native caller and handler, stopping at its
        // unconditional object pass. It never dispatches updateMenus, even
        // when the handler changes wCutsceneIndex back to $01.
        _stopAddress = 0x345b; _stopBank = -1;
        try { Call(0x7c80, 1); }
        finally { _stopAddress = -1; this[0xff70] = 0; }
    }

    internal void UpdateDeathPrelude()
    {
        // standardGameState handles $ff -> $e7 before cutscene dispatch.
        // The caller executes the bounded object pass separately.
        _stopAddress = 0x5acd; _stopBank = 1;
        try { Call(0x5abc, 1); }
        finally { _stopAddress = -1; }
    }

    internal void InitializeMenu()
    {
        // fileSelectThreadStart clears the intro/menu union before mode 0.
        Array.Clear(_memory, 0xcbb3, 0x10);
        UpdateMenu(0, 0);
    }

    internal FrontendRom(OracleGame game = OracleGame.Ages)
    {
        Game = game;
        _rom = ValidationRom.LoadCleanUs(game);
        bool ages = game == OracleGame.Ages;
        _stubThreadStart = ages ? 0x08e2 : 0x08be;
        _restartThisThread = ages ? 0x08c3 : 0x089f;
        _stopAtBoundary = StopAtBoundary;
        for (int bank = 2; bank < 8; bank++) _wram[bank] = new byte[0x1000];
        this[0xff70] = 0;
        int queue = ages ? 0xffb4 : 0xffb2;
        this[queue] = this[queue + 1] = 0xa0;
        this[0xff96] = 1; // CGB, no serial partner
        this[0xff4d] = 0x80; // initialized double-speed CGB
        this[ages ? 0xcc2c : 0xcc48] = 0xd0;
        this[0xcd25] = 0xff;
        _cpu = new OracleCpu(Read, Write, clock: null,
            (pc, detail) => new InvalidDataException($"Frontend ROM ${_bank:x2}:${pc:x4}: {detail}."));
    }

    // Run the real reset check after pollInput, stopping at either the
    // original resetGame entry or the next normal thread-dispatch instruction.
    internal bool ResetFromPhysicalPoll(byte keys, byte enabled)
    {
        this[Game == OracleGame.Ages ? 0xffb9 : 0xffb7] = enabled;
        this[0xc481] = keys;
        int entry = Game == OracleGame.Ages ? 0x0936 : 0x0912;
        _stopAddress = entry + 13;
        _stopBank = 0;
        ResetHandoff = false;
        StopAtReset = true;
        try { Call(entry, 0); }
        finally { StopAtReset = false; _stopAddress = -1; }
        return ResetHandoff;
    }

    internal void UpdateIntro(int pressed)
    {
        // the intro thread resumes with SVBK $00 (the fixed object bank).
        // $00/$01 address the same RAM, but returning A from wave helpers
        // preserves this register value and feeds the native flash counter.
        this[0xff70] = 0;
        this[0xc482] = (byte)pressed;
        this[0xcbb7]++;
        Call(0x4cc9, 3); // bank3Cutscenes.runIntro
        AdvancePalette();
    }

    internal void UpdateMenu(int pressed, int held)
    {
        this[0xc482] = (byte)pressed;
        this[0xc481] = (byte)held;
        this[0xff70] = 0;
        Call(0x412e, 2); // bank2.b2_fileSelectScreen
        AdvancePalette();
    }

    internal void AdvancePalette()
    {
        if (this[0xc4ad] > 1)
            throw new InvalidDataException($"Frontend palette thread has unsupported update rate ${this[0xc4ad]:x2} at $c4ad.");
        this[0xff70] = 2;
        Call(Game == OracleGame.Ages ? 0x56e3 : 0x554f, 1); // bank1.paletteFadeHandler
        this[0xff70] = 0;
    }

    internal void Call(int entry, int bank)
    {
        _bank = bank;
        this[0xff97] = (byte)bank;
        // full-screen decompression needs a larger instruction budget without advancing peripheral time.
        // Stop frequent preludes before opcode fetch and reserve Read traps for rare frontend handoffs.
        try
        {
            if (_stopAddress >= 0)
                _cpu.RunCallUntil(entry, _stopAtBoundary, instructionLimit: 1000000, stackAddress: 0xc2dc);
            else
                _cpu.RunCall(entry, instructionLimit: 1000000, stackAddress: 0xc2dc);
        }
        catch (OperationCanceledException) when (FileSelectHandoff || GameplayHandoff || ResetHandoff || InitializationHandoff) { }
    }

    private bool StopAtBoundary(int address) =>
        address == _stopAddress && (_stopBank < 0 || _bank == _stopBank);

    private int Read(int address)
    {
        // All four instruction handoffs are in bank zero. A switchable-bank
        // fetch cannot trigger them, even when an entry switches ROM banks.
        if (address is >= 0x4000 and < 0x8000)
        {
            // Count the executed resumeThreadNextFrameIfLcdIsOn entry in
            // both clean US ROMs. The bounded fixture holds LCD off, so the
            // caller advances the native palette for these actual requests.
            if (_bank == 0x3f && address == 0x411d && address == _cpu.InstructionAddress)
                ObjectGraphicsVBlankRequests++;
            return _rom.Span[_bank * 0x4000 + address - 0x4000];
        }
        // CGB echo RAM aliases $c000-$ddff, including the selected bank's
        // $d000-$ddff region. Native allocation failures can retain HL=$e040.
        if (address is >= 0xe000 and <= 0xfdff) return Read(address - 0x2000);
        if (_stopAtInitialization && address == _cpu.InstructionAddress &&
            address == (Game == OracleGame.Ages ? 0x341a : 0x32dc))
        {
            // initializeGame has restored save/checkpoint, display bytes and
            // Link. Room music/pack lookup and room loading follow this boundary.
            InitializationHandoff = true;
            throw new OperationCanceledException();
        }
        if (StopAtReset && address == _cpu.InstructionAddress && address == 0x0169)
        {
            // resetGame discards this call's stack and boots bank3.init.
            // Save/Quit comparisons stop at that explicit application boundary.
            ResetHandoff = true;
            throw new OperationCanceledException();
        }
        if (address == _cpu.InstructionAddress && address == _stubThreadStart)
        {
            // intro_titlescreen_state3 has already restarted THREAD_1 before
            // entering its stub. Observe the thread boundary; do not run the
            // whole cooperative main-loop scheduler inside this bounded call.
            FileSelectHandoff = true;
            throw new OperationCanceledException();
        }
        if (address == _cpu.InstructionAddress && address == _restartThisThread)
        {
            // restartThisThread: fileSelectMode1 has completed its fade and
            // selected mainThreadStart. Stop before entering the scheduler.
            GameplayHandoff = true;
            throw new OperationCanceledException();
        }
        if (address < 0x4000) return _rom.Span[address];
        if (address < 0xa000) return _vram[this[0xff4f] & 1][address - 0x8000];
        if (address < 0xc000) return _sram[address - 0xa000];
        if (address is >= 0xd000 and < 0xe000 && (this[0xff70] & 7) > 1)
            return _wram[this[0xff70] & 7][address - 0xd000];
        if (address == 0xff40) return 0;
        if (address == 0xff44) return 0x91;
        if (Allowed(address)) return this[address];
        throw new InvalidDataException($"Frontend ROM ${_bank:x2}:${_cpu.InstructionAddress:x4}: undeclared read ${address:x4}.");
    }

    private void Write(int address, int value)
    {
        if (address is >= 0xe000 and <= 0xfdff) { Write(address - 0x2000,value); return; }
        if (address == 0x2222) { _bank = value & 0x3f; return; }
        if (address < 0x8000) return; // MBC SRAM enable/bank writes; one RAM bank
        if (address < 0xa000) { _vram[this[0xff4f] & 1][address - 0x8000] = (byte)value; return; }
        if (address < 0xc000) { _sram[address - 0xa000] = (byte)value; return; }
        if (address == 0xff94) RandomCalls++;
        // showText writes the index in bank0 while retaining its caller's
        // bank. Dictionary/call expansion in bank $3f rewrites the same byte
        // without restarting the text thread.
        if (address == 0xcba2 && _bank != 0x3f) TextGeneration++;
        if (address is >= 0xc0a0 and <= 0xc0af && value != 0) Sounds.Add(value);
        if (address is >= 0xd000 and < 0xe000 && (this[0xff70] & 7) > 1)
        { _wram[this[0xff70] & 7][address - 0xd000] = (byte)value; return; }
        if (address == 0xff55 && VramDmaTransfersEnabled)
        {
            // optional bounded CGB bus boundary: native queueDmaTransfer's
            // LCD-off branch writes these registers. Copy the published
            // bytes immediately, without modeling instruction/LCD timing.
            if ((value & 0x80) != 0)
                throw new InvalidDataException($"Frontend ROM ${_bank:x2}:${_cpu.InstructionAddress:x4}: HBlank DMA is outside the LCD-off fixture.");
            int source = this[0xff51] << 8 | this[0xff52] & 0xf0;
            int destination = 0x8000 | (this[0xff53] & 0x1f) << 8 | this[0xff54] & 0xf0;
            int length = ((value & 0x7f) + 1) * 16;
            bool sourceValid = source < 0x8000 && source + length <= 0x8000 ||
                source >= 0xa000 && source + length <= 0xe000;
            if (!sourceValid || destination + length > 0xa000)
                throw new InvalidDataException($"Frontend ROM ${_bank:x2}:${_cpu.InstructionAddress:x4}: undeclared DMA ${source:x4}->${destination:x4}, length=${length:x3}.");
            for (int offset = 0; offset < length; offset++)
                _vram[this[0xff4f] & 1][destination - 0x8000 + offset] = (byte)Read(source + offset);
            source += length; destination += length;
            this[0xff51] = (byte)(source >> 8); this[0xff52] = (byte)source;
            this[0xff53] = (byte)((destination >> 8) & 0x1f); this[0xff54] = (byte)destination;
            this[0xff55] = 0xff;
            VramDmaTransfers++;
            return;
        }
        if (Allowed(address)) { this[address] = (byte)value; return; }
        throw new InvalidDataException($"Frontend ROM ${_bank:x2}:${_cpu.InstructionAddress:x4}: undeclared write ${address:x4}.");
    }

    private static bool Allowed(int address) => address is >= 0xc000 and < 0xe000 or >= 0xff80 or
        >= 0xff01 and <= 0xff07 or >= 0xff10 and <= 0xff3f or 0xff0f or 0xff40 or 0xff4d or 0xff4f or 0xff51 or 0xff52 or 0xff53 or 0xff54 or 0xff55 or 0xff70;
}
