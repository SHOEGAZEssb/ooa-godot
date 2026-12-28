namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedWarpCameraAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x1b);
                else root._seasonsGameplay!.DebugTravel(4, 0x0a);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var memory = session.Rooms.RuntimeState;
                var player = root._scene.Player;
                var oldCameraGate = world.CameraUpdatesDisabledSource;
                world.CameraUpdatesDisabledSource = static () => false;
                try
                {
                    var native = new LinkCollisionRom(bankedStack: true, game: game);
                    native[ages ? 0xcc2d : 0xcc49] = 4;
                    native[0xcd16] = 0; native[0xcd17] = 0xd0;
                    player.WarpTo(new Vector2(120, 88));
                    native[0xd00b] = 88; native[0xd00d] = 120;
                    int cameraY = ages ? 0xffaa : 0xffa8, cameraX = cameraY + 2;
                    foreach (byte mode in new byte[] { 0, 1, 2, 4, 8, 0x81 })
                    {
                        memory.SetField("wScrollMode", mode); native[0xcd00] = mode;
                        session.Transitions.SetCutsceneCameraOrigin(new Vector2(20, 12));
                        native[cameraY] = 12; native[cameraX] = 20;
                        world.SetScreenShake(3, 5, 1);
                        native[0xcd18] = 3; native[0xcd19] = 5;
                        native[ages ? 0xcc94 : 0xccae] = 1;
                        var seed = world.Random.CaptureState();
                        native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                        native.Call(ages ? 0x12ae : 0x126c, bank: 1);
                        session.Transitions.UpdateCamera();
                        world.AdvanceNativeCameraScreenShake();
                        var actual = world.Random.CaptureState();
                        FailIf(-session.Transitions.WorldToGameplayScreen(Vector2.Zero) != new Vector2(native[cameraX], native[cameraY]),
                            $"{game}: native camera admission mask {mode:x2} must gate actual position as well as shake.");
                        FailIf(memory.ReadField("wScrollMode") != native[0xcd00],
                            $"{game}: camera scroll publication for mask {mode:x2}: clone ${memory.ReadField("wScrollMode"):x2}, ROM ${native[0xcd00]:x2}.");
                        FailIf(actual.Rng1 != native[0xff94] || actual.Rng2 != native[0xff95] ||
                            world.ScreenShakeCounter != native[0xcd18] || world.HorizontalScreenShakeCounter != native[0xcd19],
                            $"{game}: native camera admission mask {mode:x2} differs from engine RNG/counters.");
                    }
                    // Even an aligned large-room camera publishes bit7 while
                    // text is active, then clears it when the same target is
                    // sampled after dismissal.
                    var dialogue = root._scene.Dialogue;
                    session.Transitions.SetCutsceneCameraOrigin(new Vector2(40, 24));
                    native[cameraX] = 40; native[cameraY] = 24;
                    memory.SetField("wScrollMode", 1); native[0xcd00] = 1;
                    dialogue.ShowGameplayMessage("Camera test.", 88); native[0xcba0] = 1;
                    native.Call(ages ? 0x12ae : 0x126c, bank: 1);
                    session.Transitions.UpdateCamera();
                    FailIf(native[0xcd00] != 0x81 || memory.ReadField("wScrollMode") != native[0xcd00] ||
                        -session.Transitions.WorldToGameplayScreen(Vector2.Zero) != new Vector2(40, 24),
                        $"{game}: active text must keep the aligned camera still and set bit7.");
                    dialogue.Close(); native[0xcba0] = 0;
                    native.Call(ages ? 0x12ae : 0x126c, bank: 1);
                    session.Transitions.UpdateCamera();
                    FailIf(native[0xcd00] != 1 || memory.ReadField("wScrollMode") != native[0xcd00],
                        $"{game}: an aligned camera must clear bit7 on the first update after text.");

                    const byte transition = 8;
                    native[0xcd00] = 1;
                    native[ages ? 0xcc49 : 0xcc65] = transition;
                    native.Call(ages ? 0x6163 : 0x5ffe, bank: 1);
                    memory.SetField("wScrollMode", 1);
                    player.RequestNativeWarp(transition);
                    FailIf(memory.ReadField("wScrollMode") != native[0xcd00] ||
                        memory.ReadField("wDisabledObjects") != native[ages ? 0xcc8a : 0xcca4] ||
                        memory.ReadField("wLinkForceState") != native[ages ? 0xcc4f : 0xcc6a] ||
                        memory.ReadField("wWarpTransition") != native[ages ? 0xcc49 : 0xcc65],
                        $"{game}: source warp request must publish scroll, category mask and force state together.");
                    memory.SetField("wLinkForceState", 0); memory.SetField("wDisabledObjects", 0);
                    memory.SetField("wScrollMode", 1);
                }
                finally { world.CameraUpdatesDisabledSource = oldCameraGate; world.ClearScreenShakeCounters(); }
            });
    }
}
