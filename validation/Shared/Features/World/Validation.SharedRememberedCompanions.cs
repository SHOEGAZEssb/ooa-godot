
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedRememberedCompanions()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var state = OracleRuntimeState.CreateInitialized(game);
            var save = OracleSaveData.CreateStandardGame(game);
            // include/wram.s: the five live bytes move from $cc24 to $cc40;
            // DeathRespawnStruct's saved bytes remain $c631-$c633/$c636-$c637.
            int first = game == OracleGame.Ages ? 0xcc24 : 0xcc40;
            int other = game == OracleGame.Ages ? 0xcc40 : 0xcc24;
            byte[] sentinel = [0xa0, 0xa1, 0xa2, 0xa3, 0xa4];
            for (int i = 0; i < sentinel.Length; i++) state.SetWramByte(other + i, sentinel[i]);
            const int group = 0, room = 0x97;
            foreach (int id in new[] { SpecialObjectId.Ricky, SpecialObjectId.Dimitri, SpecialObjectId.Moosh })
            {
                CompanionRuntimeState.Remember(state, id, group, room, new(0x58 + 0.75f, 0x38 + 0.25f));
                FailIf(!Enumerable.Range(0, 5).Select(i => state.ReadWramByte(first + i))
                        .SequenceEqual(new byte[] { (byte)id, group, room, 0x38, 0x58 }) ||
                    !CompanionRuntimeState.TryGetRemembered(state, id, group, room, out var position) ||
                    position != new Vector2(0x58, 0x38) ||
                    CompanionRuntimeState.TryGetRemembered(state, id, group + 1, room, out _) ||
                    CompanionRuntimeState.TryGetRemembered(state, id, group, room + 1, out _) ||
                    CompanionRuntimeState.TryGetRemembered(state, SpecialObjectId.Raft, group, room, out _),
                    $"{game}: remembered SPECIALOBJECT ${id:x2} must match its ID, group and room.");

                CompanionRuntimeState.ForgetRemembered(state);
                FailIf(state.ReadWramByte(first) != 0 || state.ReadWramByte(first + 2) != room ||
                    state.ReadWramByte(first + 3) != 0x38 || state.ReadWramByte(first + 4) != 0x58 ||
                    CompanionRuntimeState.TryGetRemembered(state, 0, group, room, out _) ||
                    CompanionRuntimeState.TryGetRemembered(state, id, group, room, out _),
                    $"{game}: clearing the ID must invalidate the remembered position while preserving its bytes.");
            }
            save.WriteWramByte(0xc635, 0x6e);
            save.SetDeathRespawnPoint(2, 0x2d, 3, 1, 0x48, 0x68,
                new RememberedCompanion(0x0c, 1, 0x2d, 0x58, 0x78), 0xd1);
            CompanionRuntimeState.RestoreRememberedFromDeathRespawn(state, save);
            FailIf(!Enumerable.Range(0, 5).Select(i => state.ReadWramByte(first + i))
                    .SequenceEqual(new byte[] { 0x0c, 1, 0x2d, 0x58, 0x78 }) ||
                save.ReadWramByte(0xc634) != 0xd1 || save.ReadWramByte(0xc635) != 0x6e ||
                CompanionRuntimeState.ReadRemembered(state) != new RememberedCompanion(0x0c, 1, 0x2d, 0x58, 0x78) ||
                !Enumerable.Range(0, 5).Select(i => state.ReadWramByte(other + i)).SequenceEqual(sentinel),
                $"{game}: checkpoint restore must copy the native remembered bytes, preserving skipped saved and unrelated live bytes.");
            byte[] original = state.CaptureState().Wram;
            var wrongGame = OracleSaveData.CreateStandardGame(game == OracleGame.Ages ? OracleGame.Seasons : OracleGame.Ages);
            foreach (Action mutation in new Action[] {
                () => CompanionRuntimeState.RestoreRememberedFromDeathRespawn(state, wrongGame),
                () => CompanionRuntimeState.InstallPreset(state, wrongGame, Vector2.Zero),
                () => CompanionRuntimeState.BeginAnimalRide(state, wrongGame, 0x0b, Vector2.Zero, 0) })
            {
                bool rejected = false;
                try { mutation(); }
                catch (ArgumentException) { rejected = true; }
                FailIf(!rejected || !state.CaptureState().Wram.SequenceEqual(original),
                    "Cross-game companion/checkpoint mutation must fail before changing live bytes.");
            }
        }
    }
}
