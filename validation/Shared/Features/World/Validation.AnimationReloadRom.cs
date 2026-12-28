namespace Oracles;

public sealed partial class ValidationRoot
{
    // direct-load fixtures. Ages group $01 has two tracks still queued after its first upload.
    // Biggoron's talking group $0d queues the open mouth just before switching to idle $0b.
    [Godot.IgnoreMember]
    private void ValidateAgesAnimationReloadRom() =>
        CheckAnimationReload(OracleGame.Ages, 0x01, 0x07, switchAfterUpdates: 2, pending: 2);

    [Godot.IgnoreMember]
    private void ValidateSeasonsAnimationReloadRom() =>
        CheckAnimationReload(OracleGame.Seasons, 0x0d, 0x0b, switchAfterUpdates: 16, pending: 1);

    private static void CheckAnimationReload(OracleGame game, byte initial, byte replacement, int switchAfterUpdates, int pending)
    {
        const int scrollMode = 0xcd00, tilesetAnimation = 0xcd25, queue = 0xdb90, queueBank = 2;
        bool ages = game == OracleGame.Ages;
        int head = ages ? 0xcce4 : 0xccfa, tail = head + 1;
        int load = ages ? 0x3659 : 0x3600, update = ages ? 0x5906 : 0x575e;
        var rom = new FrontendRom(game) { VramDmaTransfersEnabled = true };
        rom[scrollMode] = 1;
        rom[tilesetAnimation] = initial;
        var data = new OracleAnimationData(OracleAssetPack.ForGame(game));
        var playback = new OracleAnimationData.DirectPlayback();
        var uploaded = new List<int>();
        string context = $"{game} loadAnimationData ${initial:x2} -> ${replacement:x2}";

        Load(initial);
        for (int tick = 1; tick <= switchAfterUpdates; tick++) Advance(initial, tick);
        FailIf(rom[head] != 1 || rom[tail] - rom[head] != pending,
            $"{context} expected one upload and {pending} pending, got head {rom[head]}, tail {rom[tail]}.");
        Load(replacement);
        // the first update only queues the replacement. Its upload follows one update later.
        for (int tick = 1; tick <= 3; tick++) Advance(replacement, tick);
        FailIf(rom.VramDmaTransfers != 2, $"{context} expected exactly one upload per group.");

        void Load(byte group)
        {
            const int caller = 0xc100;
            byte[] code = [0x3e, group, 0xcd, (byte)load, (byte)(load >> 8), 0xc9]; // ld a,group / call loadAnimationData / ret
            for (int i = 0; i < code.Length; i++) rom[caller + i] = code[i];
            rom.Call(caller, 0);
            FailIf(rom[head] != 0 || rom[tail] != 0, $"{context} ROM queue did not reset on load ${group:x2}.");
            data.LoadDirect(playback, group);
        }

        void Advance(byte group, int tick)
        {
            int before = rom.VramDmaTransfers;
            rom.Call(update, 4);
            int? expected = rom.VramDmaTransfers == before ? null : rom.BankByte(queueBank, queue + rom[head]);
            int? actual = playback.Advance();
            FailIf(actual != expected, $"{context} group ${group:x2} update {tick} " +
                $"upload {actual?.ToString("x2") ?? "none"}/ROM {expected?.ToString("x2") ?? "none"}.");
            if (actual.HasValue) uploaded.Add(actual.Value);
            // previously drained tiles survive the switch, including the first update with no DMA.
            int[] headers = uploaded.ToArray();
            for (int tile = 0; tile < 256; tile++)
            {
                if (!data.TryGetOverride(headers, tile, out var image, out int source)) continue;
                int columns = image.GetWidth() / 8;
                for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int at = 0x8800 + tile * 16 + y * 2, bit = 7 - x;
                    int native = ((rom.VramByte(1, at) >> bit) & 1) | (((rom.VramByte(1, at + 1) >> bit) & 1) << 1);
                    int shade = Mathf.RoundToInt((1 - image.GetPixel(source % columns * 8 + x, source / columns * 8 + y).R) * 3);
                    FailIf(shade != native, $"{context} group ${group:x2} update {tick} tile ${tile:x2} pixel {x},{y} {shade}/ROM {native}.");
                }
            }
        }
    }
}
