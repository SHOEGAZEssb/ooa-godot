
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateFallingBoulderPublicationRom()
    {
        foreach (int subid in new[] { 0,1,2,3 })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(1,0x33); _entities.Clear();
            _player.WarpTo(new(120,72));
            var data = new FallingBoulderDatabase(AgesGameContent.AssetRoot);
            Vector2 start = new(0x48,8);
            var boulder = new FallingBoulder(_runtimeState,subid,start,data,_random,_sound.PlaySound,_currentRoom,_entities.ToScreen);
            _entities.AddEntity(new FallingBoulderRoomEntity(boulder));
            var seed = _random.CaptureState();
            var native = new SomariaRom(_saveData,seed,_currentRoom,0,120,72);
            int address = 0xd0c0 + boulder.PartSlot*0x100;
            native[address] = 1; native[address+1] = 0x45; native[address+2] = (byte)subid;
            native[address+0xb] = (byte)start.Y; native[address+0xd] = (byte)start.X;
            // Visit only through first bounce. Source animation initialization and
            // subsequent drawing have separate coverage; no fake cursor is seeded.
            for (int tick = 0; tick <= data.Delays[subid]; tick++)
            {
                boulder.UpdateFrame(tick);
                native.AdvanceParts(tick);
                var captured = TasObjectSlots.CaptureSlot(_gameplaySession!,_player,true, "part", boulder.PartSlot);
                var fields = new List<(string Field,int Expected)> { ("enabled",native[address]),("id",native[address+1]),
                    ("subid",native[address+2]),("state",native[address+4]),("x_fixed",native.Word(address+0xc)),
                    ("y_fixed",native.Word(address+0xa)),("speed",native[address+0x10]),
                    ("var30",native[address+0x30]),("var31",native[address+0x31]),("z_fixed",unchecked((short)native.Word(address+0xe))) };
                fields.Add(("visible_flags",native[address+0x1a]));
                if (boulder.Visible) fields.Add(("oam_flags",native[address+0x1c]));
                if (boulder.State == 1) fields.Add(("counter1",native[address+6]));
                if (boulder.State == 2) { fields.Add(("angle",native[address+9])); fields.Add(("speed_z",unchecked((short)native.Word(address+0x14)))); }
                foreach (var (field,expected) in fields)
                    FailIf(captured.occupied != true || !captured.fields.ContainsKey(field) ||
                        Convert.ToInt32(captured.fields[field]) != expected,
                        $"Boulder {subid:x2} visit{tick} field {field} differs.");
                FailIf(boulder.Visible != ((native[address+0x1a]&0x80) != 0) || RandomDiffers(seed,native[0xff94],native[0xff95],native.RandomCalls),
                    $"Boulder {subid:x2} visit{tick} visibility/RNG differs.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidatePartInitializationGatesRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (string gate in new[] { "text", "mask08", "mask80" })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0xa1); _entities.Clear();
            _inventory.SetScriptedEquippedItems(0, 0); _player.WarpTo(new(120, 40)); _player.BeginCutsceneControl();
            var fire = _entities.Spawn<ZoraFireProjectile>(new ZoraFireSpawn(new(64, 72), 0x19));
            var beam = _entities.Spawn<BeamosBeamPart>(new BeamosBeamSpawn(new(80, 72), 8, 0));
            var bone = _entities.Spawn<StalfosBoneProjectile>(new StalfosBoneSpawn(new(88, 72)));
            var boulder = new FallingBoulder(_runtimeState, 0, new(96, 72), new FallingBoulderDatabase(AgesGameContent.AssetRoot), _random, _sound.PlaySound, _currentRoom, _entities.ToScreen);
            _entities.AddEntity(new FallingBoulderRoomEntity(boulder));
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 120, 40);
            int[] ids = [0x19, 0x29, 0x1c, 0x45]; int[] xs = [64, 80, 88, 96];
            for (int index = 0; index < ids.Length; index++)
            {
                int at = 0xd0c0 + index * 256;
                native[at] = 1; native[at + 1] = (byte)ids[index];
                native[at + 11] = 72; native[at + 13] = (byte)xs[index]; native[at + 9] = 8;
            }
            var previousText = _entities.TextActiveSource; bool held = true;
            _entities.TextActiveSource = () => held && gate == "text";
            void Gates()
            {
                native[0xcc8a] = held && gate == "mask08" ? (byte)8 : held && gate == "mask80" ? (byte)0x80 : (byte)0;
                native[0xcba0] = held && gate == "text" ? (byte)1 : (byte)0;
                _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, native[0xcc8a]);
            }
            try
            {
                Gates();
                StepGameplayUpdates(3, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceParts(_entities.FrameCounter);
                    FailIf(fire.State != 1 || beam.State != 1 || bone.State != HostileProjectileState.Flying || boulder.State != 1 ||
                        native[0xd0c4] != 1 || native[0xd1c4] != 1 || native[0xd2c4] != 1 || native[0xd3c4] != 1 ||
                        fire.NativeVisibleFlags != native[0xd0da] ||
                        fire.Counter != 8 || native[0xd0c6] != 8 || beam.Counter != 2 || native[0xd1c6] != 2 ||
                        boulder.Counter != 0x2d || native[0xd3c6] != 0x2d,
                        $"PART $19/$29/$1c/$45 must initialize once, then freeze state/counters under {gate}.");
                });
                held = false; Gates();
                StepGameplayUpdates(1, Vector2.Zero, batched: batched); native.AdvanceParts(_entities.FrameCounter);
                FailIf(fire.Counter != 7 || native[0xd0c6] != 7 || beam.Counter != 1 || native[0xd1c6] != 1 ||
                    boulder.Counter != 0x2c || native[0xd3c6] != 0x2c,
                    "The first unrestricted PART pass must resume each source counter exactly once.");
                held = true; Gates();
                StepGameplayUpdates(2, Vector2.Zero, batched: batched, afterUpdate: () => native.AdvanceParts(_entities.FrameCounter));
                FailIf(fire.Counter != 7 || beam.Counter != 1 || boulder.Counter != 0x2c,
                    "Reapplying a restricted PART gate must preserve initialized counters.");
            }
            finally { _entities.TextActiveSource = previousText; _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0); }
            _entities.Clear();
        }
        ReinitializeGameplayForValidation();
    }
}
