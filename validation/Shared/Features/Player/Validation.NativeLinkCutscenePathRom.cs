namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedLinkIdOverrideRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var player = root._scene.Player;
                var memory = root._gameplaySession!.Rooms.RuntimeState;
                var native = new LinkCollisionRom(game: game);
                int address = memory.FieldAddress("wLinkIDOverride");
                foreach (int id in new[] { SpecialObjectId.LinkCutscene, SpecialObjectId.Link })
                {
                    for (int offset = 1; offset <= 5; offset++)
                    {
                        byte value = (byte)(0x20 + offset);
                        memory.SetWramByte(0xd000 + offset, value);
                        native[0xd000 + offset] = value;
                    }
                    player.RequestNativeLinkId(id);
                    native.Call(game == OracleGame.Ages ? 0x2acf : 0x2a16, bank: 0, accumulator: id);
                    FailIf(memory.ReadField("wLinkIDOverride") != native[address],
                        $"{game}: shared Link ID request byte differs.");
                    for (int offset = 1; offset <= 5; offset++)
                        FailIf(memory.ReadWramByte(0xd000 + offset) != native[0xd000 + offset],
                            $"{game}: shared Link ID override offset {offset} differs.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateAgesLinkCutscenePathsRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            var player = root._scene.Player;
            var session = root._gameplaySession!;
            var memory = session.Rooms.RuntimeState;
            session.Entities.Clear();
            object owner = new();
            foreach (var (path, start) in new (int, Vector2)[]
            {
                (0, new(80.25f, 56.75f)),
                (0, new(94.25f, 70.75f)),
                (1, new(68.25f, 83.75f)),
                (2, new(80.25f, 56.75f))
            })
            {
                player.WarpTo(start);
                player.SetScriptedPosition(start);
                var native = new LinkCollisionRom();
                int request = memory.FieldAddress("wLinkIDOverride");
                native.Word(0xd00a, (int)(start.Y * 256));
                native.Word(0xd00c, (int)(start.X * 256));
                foreach (int offset in new[] { 8, 9, 0x20, 0x21, 0x22, 0x23, 0x30, 0x31 })
                    native[0xd000 + offset] = memory.ReadWramByte(0xd000 + offset);
                player.RequestAgesLinkCutscenePath(owner, path);
                native.Call(0x6bb1, bank: 0x15, accumulator: path);
                Check("request");
                int updates = 0;
                while (native[request] != 0x80 && updates++ < 128)
                {
                    if (native[request] != 0)
                    {
                        native[0xd001] = (byte)(native[request] & 0x7f);
                        native[request] = 0;
                    }
                    native.Call(0x74a7, bank: 6);
                    player.AdvanceApplicationUpdate();
                    Check($"visit {updates}");
                    foreach (int offset in new[] { 8, 9, 0x10, 0x1a, 0x20, 0x21, 0x22, 0x23, 0x30, 0x31, 0x3d })
                        FailIf(memory.ReadWramByte(0xd000 + offset) != native[0xd000 + offset],
                            $"path {path}, update {updates}: ${0xd000 + offset:x4}: runtime {memory.ReadWramByte(0xd000 + offset):x2} ROM {native[0xd000 + offset]:x2}.");
                    FailIf((int)(player.PrecisePosition.Y * 256) != native.Word(0xd00a) ||
                        (int)(player.PrecisePosition.X * 256) != native.Word(0xd00c),
                        $"path {path}, update {updates}: native coordinate differs.");
                }
                FailIf(updates >= 128 || !player.AgesLinkCutscenePathActive(owner),
                    $"path {path}: normal Link override was not deferred to its next visit.");
                player.AdvanceApplicationUpdate();
                FailIf(player.AgesLinkCutscenePathActive(owner) || memory.ReadWramByte(0xd001) != 0 ||
                    memory.ReadWramByte(0xd004) != 1 || memory.ReadWramByte(0xd030) != 0x10 ||
                    memory.ReadWramByte(0xd020) != 2,
                    $"path {path}: normal Link was not restored with the native initial animation.");
                void Check(string phase)
                {
                    FailIf(memory.ReadField("wLinkIDOverride") != native[request],
                        $"path {path} {phase}: pending special object differs.");
                    for (int offset = 1; offset <= 5; offset++)
                        FailIf(memory.ReadWramByte(0xd000 + offset) != native[0xd000 + offset],
                            $"path {path} {phase}: native object offset {offset} differs.");
                }
            }
        });
    }
}
