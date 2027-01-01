using System.IO;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedTasGameplayPaintRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root => CheckTasGameplayPaint(root, game));
    }

    private void CheckTasGameplayPaint(FrontendValidationRoot root, OracleGame game)
    {
        var session = root._gameplaySession!;
        var room = session.Rooms.CurrentRoom;
        var memory = session.Rooms.RuntimeState;
        var link = root._scene.Player;
        session.Entities.Clear();
        for (int x = 8; x < room.Width; x += 16)
            room.SetPositionTileAndCollision(new(x, 56), 0xa0, 0, 0);
        link.WarpTo(new(72, 56));
        link.Face(Vector2I.Right);
        session.Inventory.SetScriptedActiveRing(0xff);
        var rom = new BraceletRom(room, link.Position, ObjectDirection.Right, 0xff, game: game);
        rom.LoadSave(session.Rooms.SaveData);
        rom.InitializeWalkingAnimation();
        LinkNativeAnimationDatabase.For(session.Rooms.AssetRoot).Set(memory, 0x10);
        // stage an active seed and ITEM_DUST at birth. Both games then run the
        // physical item dispatcher and walking animation for every input.
        int timer = memory.FieldAddress("wPegasusSeedCounter");
        memory.SetField("wPegasusSeedCounter", 1, 1);
        rom.SetNativeByte(timer + 1, 1);
        session.Entities.RequestPegasusDust(((PlayerWorld)link.World).Satchel.Pegasus, signal: false);
        rom[0xdf00] = 3;
        rom[0xdf01] = 0x1a;

        var directory = Directory.CreateTempSubdirectory("oracle-tas-paint-");
        try
        {
            var rows = new Queue<string>();
            using var replay = new TasReplayCapture("", directory.FullName, capturePixels: false,
                livePlayback: true, liveInput: () => rows.TryDequeue(out var row) ? row : null);
            int frame = memory.FrameCounter;
            bool visible = false, hidden = false;
            for (int tick = 0; tick < 64; tick++)
            {
                int keys = (tick / 12 & 1) == 0 ? 0x10 : 0x20;
                bool paint = tick != 7;
                rows.Enqueue($"{keys}\t{(tick % 12 == 0 ? keys : 0)}\t1\t{(paint ? 1 : 0)}");
                var step = root.AdvanceTasPlan(replay);
                FailIf(step != (paint ? GameRoot.TasPlanResult.Paint : GameRoot.TasPlanResult.Continue) ||
                    replay.UpdateCount != tick + 1, $"{game} TAS row {tick} changed the plan.");
                // the LCD shows the OAM prepared by the preceding thread visit.
                if (paint) CheckPicture(tick);
                for (int repeat = 0; tick == 23 && repeat < 3; repeat++)
                {
                    rows.Enqueue("0\t0\t0\t1");
                    FailIf(root.AdvanceTasPlan(replay) != GameRoot.TasPlanResult.Paint ||
                        replay.UpdateCount != tick + 1, $"{game} repeat paint consumed input.");
                    CheckPicture(tick);
                }
                rom.UpdateLinkItems(++frame, keys);
            }
            FailIf(root.AdvanceTasPlan(replay) != GameRoot.TasPlanResult.End || !visible || !hidden,
                $"{game} missing alternating dust or final update.");
            CheckPicture(64);

            void CheckPicture(int visit)
            {
                var dust = session.Entities.ReservedPegasusDust!;
                FailIf((int)(link.PrecisePosition.X * 256) != rom.Word(0xd00c) ||
                    dust.Substate != rom[0xdf05] || dust.NativeCounter != rom[0xdf06] ||
                    dust.Visible != ((rom[0xdf1a] & 0x80) != 0) || dust.TileBase != rom[0xdf1d] ||
                    dust.Visible && dust.Position != new Vector2(rom[0xdf0d], rom[0xdf0b]),
                    $"{game} TAS paint {visit}, X {link.PrecisePosition.X}/{rom.Word(0xd00c)/256f}, " +
                    $"dust {dust.Substate}/{rom[0xdf05]} counter {dust.NativeCounter}/{rom[0xdf06]} " +
                    $"visible {dust.Visible}/{rom[0xdf1a]:x2} tile {dust.TileBase:x2}/{rom[0xdf1d]:x2}.");
                if (rom[0xdf05] != 2) return;
                visible |= dust.Visible;
                hidden |= !dust.Visible;
            }
        }
        finally { directory.Delete(recursive: true); }
    }
}
