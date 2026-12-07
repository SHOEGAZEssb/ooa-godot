namespace Oracles;

// Run link.s:warpTransition7 once per Link update, stopping at its tail calls to playSound.
internal sealed class HollyChimneyRom : RomFixture
{
    internal HollyChimneyRom() : base("Seasons Holly chimney", 5, OracleGame.Seasons)
    {
        _caller = [0x16, 0xd0, 0xc3, 0xde, 0x4b]; // D = Link; JP warpTransition7.
        _memory[0xff97] = 5;
        _memory[0xd004] = 0x0a;
        _memory[0xd00b] = 8;
        _memory[0xd00d] = 0x48;
        _memory[0xcc49] = 3;
        _memory[0xcc4c] = 0xa3;
    }

    internal void Advance() => _cpu.RunCallUntil(0xc100, pc => pc == 0x0c74, instructionLimit: 2000);
    internal byte this[int address] => _memory[address];
    protected override bool RomBankAllowed(int bank) => bank is 3 or 5 or 6;
    protected override bool Allowed(int address) => address is >= 0xd000 and < 0xd040 or
        >= 0xdfe0 and <= 0xdff1 or >= 0xff80 and <= 0xffaf or >= 0xcec0 and <= 0xcec7 or
        >= 0xc62b and <= 0xc637 or >= 0xcc40 and <= 0xcc4e or 0xcc86 or 0xcc87 or 0xcd18 or 0xcd19;
}
