
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSwitchHookTektiteRom()
    {
        LoadValidationRoom(1, 0x2c);
        foreach (int releaseHeight in new[] { 0, -4 })
        {
            var enemy = new TektiteCharacter();
            var random = new OracleRandom();
            enemy.Initialize(EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot).Get(EnemyId.Tektite),
                _currentRoom, new(88.25f, 72.5f), random, _ => { });
            enemy.UpdateFrame(new(100, 72));
            var seed = random.CaptureState();
            var rom = new EnemyStatusRom(_currentRoom, _saveData, seed.Calls);
            rom[0xff94] = seed.Rng1; rom[0xff95] = seed.Rng2;
            const int address = 0xd080;
            rom[address] = 1; rom[address + 1] = EnemyId.Tektite;
            rom[address + 4] = (byte)enemy.State;
            rom[address + 6] = (byte)enemy.Counter1;
            rom[address + 7] = (byte)enemy.Counter2;
            rom.Word(address + 10, (int)(enemy.Position.Y * 256));
            rom.Word(address + 12, (int)(enemy.Position.X * 256));
            rom[address + 0x1a] = 0xc2; // real native tektite state0 draw publication.
            rom[address + 0x24] = 0xb0;
            rom[address + 0x25] = (byte)ObjectCollisionDatabase.For(AgesGameContent.AssetRoot).EnemyMode(EnemyId.Tektite);
            rom[address + 0x26] = (byte)enemy.Record.RadiusY;
            rom[address + 0x27] = (byte)enemy.Record.RadiusX;
            rom[address + 0x29] = (byte)enemy.Health;
            rom[address + 0x31] = 90; // tektite.s, even subid minimum wait.
            rom.HitWithSword(ItemCollisionType.SwitchHook, 0);
            enemy.BeginSwitchHook(new(87, 72));
            FailIf(rom[address + 4] != 3 || rom[address + 5] != 0 ||
                (rom[address + 0x24] & 0x80) != 0 || !enemy.SwitchHookHeld,
                "Original Tektite must enter the hook state on contact.");
            int update = 0;
            void Tick()
            {
                enemy.UpdateFrame(new(100, 72));
                rom.Update(update++, new(100, 72));
                var current = random.CaptureState();
                FailIf((int)enemy.State != rom[address + 4] || enemy.SwitchHookSubstate != rom[address + 5] ||
                    enemy.Counter1 != rom[address + 6] || enemy.Counter2 != rom[address + 7] ||
                    (enemy.ZFixed & 0xffff) != rom.Word(address + 14) ||
                    enemy.Position != new Vector2(rom.Word(address + 12) / 256f, rom.Word(address + 10) / 256f) ||
                    enemy.CollisionEnabled != ((rom[address + 0x24] & 0x80) != 0) ||
                    enemy.NativeVisibleFlags != rom[address+0x1a] ||
                    current.Calls - seed.Calls != rom.RandomCalls || current.Rng1 != rom[0xff94] || current.Rng2 != rom[0xff95],
                    $"Original Tektite hook state, position, landing counter or RNG differs at update {update}.");
            }
            Tick(); Tick();
            enemy.CopySwitchHookPosition(new(104, 88), releaseHeight);
            rom[address + 11] = 88; rom[address + 13] = 104;
            rom[address + 15] = unchecked((byte)releaseHeight);
            enemy.SwapSwitchHook(); rom[address + 5] = 2; Tick();
            enemy.ReleaseSwitchHook(); rom[address + 5] = 3;
            int ticks = 0;
            do { Tick(); ticks++; } while (enemy.State == TektiteState.SwitchHook && ticks < 20);
            FailIf(enemy.State != TektiteState.Waiting || ticks != (releaseHeight == 0 ? 1 : 9) ||
                random.Calls != seed.Calls + 1,
                "Tektite must consume its shared landing RNG once, exactly at release landing.");
            enemy.Free();
        }
    }
}
