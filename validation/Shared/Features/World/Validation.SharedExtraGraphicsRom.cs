namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedExtraGraphicsRom()
    {
        foreach (var (game, enemy) in new (OracleGame, byte)[]
        { (OracleGame.Ages, 0x78), (OracleGame.Ages, AgesEnemyId.Octogon), (OracleGame.Seasons, 0x79) })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                session.Entities.Clear();
                var memory = session.Rooms.RuntimeState;
                string assetRoot = session.Rooms.AssetRoot;
                // Pumpkin Head, Octogon and Dodongo use the shared boss extra-graphics request.
                byte header = EnemyDefinitionDatabase.For(assetRoot).GraphicsHeader(enemy);
                byte shadow = PartGraphicsHeaders.For(assetRoot).Get(PartId.Shadow);
                int headers = memory.FieldAddress("wLoadedObjectGfx"), cursor = headers - 2;
                var graphics = new ObjectGraphicsLoadState(memory);
                graphics.ClearResidentHeaders();
                var native = new BraceletRom(session.Rooms.CurrentRoom, root._scene.Player.Position, 0, 0xff, game: game);
                for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
                // Put the boss at the last slot and a live shadow immediately after it.
                // The native chain wraps and must relocate that shadow without evicting it.
                memory.SetWramByte(cursor, 0);
                native.SetNativeByte(cursor, 0);
                memory.SetWramByte(headers + 14, header);
                memory.SetWramByte(headers, shadow);
                native.SetResidentObjectGraphics(7, header);
                native.SetResidentObjectGraphics(0, shadow);
                var parent = new ItemPhaseValidationEntity(() => { });
                var child = new ItemPhaseValidationEntity(() => { });
                try
                {
                    graphics.RequireForRoomObject(parent, header);
                    graphics.RequireForRoomObject(child, shadow);
                    native[0xd080] = 1; native[0xd081] = enemy;
                    native[0xd0c0] = 1; native[0xd0c1] = PartId.Shadow;
                    memory.SetField("wEnemyIDToLoadExtraGfx", enemy);
                    native.SetNativeByte(memory.FieldAddress("wEnemyIDToLoadExtraGfx"), enemy);
                    // Original header chains $bc/$bd/$be (Ages) and
                    // $a8..$ac (Seasons) wait once on the base and once
                    // after each additional header's sprite-base redraw.
                    int waits = game == OracleGame.Ages ? 3 : 5;
                    FailIf(graphics.PendingExtraGraphicsWaits() != waits,
                        $"{game}: extra graphics native VBlank chain must have {waits} waits.");
                    native.RefreshObjectGraphics();
                    int actualWaits = graphics.RunPendingExtraGraphics().Count();
                    FailIf(actualWaits != waits,
                        $"{game}: actual graphics continuation must yield {waits} times, got {actualWaits}.");
                    FailIf(graphics.PendingExtraGraphicsWaits() != 0,
                        $"{game}: a completed extra graphics request must not schedule another wait.");
                    Check("chain insertion and relocation");
                    native.RefreshObjectGraphics();
                    graphics.RefreshNativeUsage();
                    Check("subsequent native lease refresh");
                }
                finally { parent.Node.Free(); child.Node.Free(); }

                // The ordinary main visit refreshes pending extra graphics
                // before menus/objects, not when the next room is initialized.
                session.Entities.ObjectGraphics.ClearResidentHeaders();
                for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
                native[0xd080] = 0; native[0xd0c0] = 0;
                memory.SetWramByte(cursor, 0);
                native.SetNativeByte(cursor, 0);
                memory.SetWramByte(headers + 14, header);
                native.SetResidentObjectGraphics(7, header);
                memory.SetField("wEnemyIDToLoadExtraGfx", enemy);
                memory.SetField("wLoadedTreeGfxIndex", enemy);
                native.SetNativeByte(memory.FieldAddress("wEnemyIDToLoadExtraGfx"), enemy);
                native.RefreshObjectGraphics();
                var app = new ApplicationValidationFixture(root);
                // The foreground refresh yields to the original independent
                // palette thread even before the game-key sample.
                session.Transitions.BeginNativeWhiteFade(false, advanceDuringGraphicsTransfer: true);
                native.SetNativeByte(memory.FieldAddress("wPaletteThread_mode"), 2);
                native.SetNativeByte(memory.FieldAddress("wPaletteThread_speed"), 1);
                native.SetNativeByte(0xc2ff, 32);
                memory.SetField("wGameKeysPressed", 0);
                memory.SetField("wGameKeysJustPressed", 0);
                native.SetNativeByte(memory.FieldAddress("wGameKeysPressed"), 0);
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!session.ForegroundGraphicsWaiting,
                    $"{game}: a foreground refresh must yield before menu and object input.");
                int foregroundWaits = game == OracleGame.Ages ? 3 : 5;
                app.StepHostUpdates(foregroundWaits - 1, Vector2.Zero, batched: batched);
                for (int visit = 0; visit < foregroundWaits; visit++) native.AdvancePaletteThread();
                FailIf(session.Transitions.NativePaletteFadeOffset != native.ReadNativeByte(0xc2ff),
                    $"{game}: the foreground graphics VBlanks must advance the independent palette.");
                FailIf(!session.ForegroundGraphicsWaiting ||
                    memory.ReadField("wGameKeysPressed") != 0,
                    $"{game}: the game-key sample must wait for the final VBlank.");
                // A fresh direction poll on the final VBlank belongs to the
                // same main-thread visit rather than the next one.
                native.SamplePhysicalGameKeys(0x10);
                app.StepHostUpdates(1, Vector2.Right, batched: batched);
                FailIf(memory.ReadField("wGameKeysPressed") != native.ReadNativeByte(memory.FieldAddress("wGameKeysPressed")) ||
                    memory.ReadField("wGameKeysJustPressed") != native.ReadNativeByte(memory.FieldAddress("wGameKeysJustPressed")),
                    $"{game}: resumed foreground must sample the new physical poll.");
                FailIf(session.ForegroundGraphicsWaiting,
                    $"{game}: the native extra graphics chain must finish on its final VBlank.");
                Check("ordinary foreground refresh");
                session.Transitions.CancelNativeWhiteFade(clearPresentation: true);
                FailIf(memory.ReadField("wLoadedTreeGfxIndex") != 0,
                    $"{game}: ordinary gameplay must consume the pending refresh before the next objects.");

                // cutscene0a is the credits entry in both original ROMs.
                // Execute its actual handler with a blocked palette wait;
                // unlike cutscene01 it must not consume the tree request.
                byte previous = memory.ReadWramByte(NativeCutsceneRequest.IndexAddress);
                memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 0x0a);
                memory.SetField("wLoadedTreeGfxIndex", enemy);
                native.SetNativeByte(memory.FieldAddress("wLoadedTreeGfxIndex"), enemy);
                native.SetNativeByte(0xc2ef, 0x0a);
                native.SetNativeByte(memory.FieldAddress("wPaletteThread_mode"), 1); // active palette mode holds credits initialization
                native.AdvanceCreditsDispatch();
                root.Step(1, batched);
                FailIf(memory.ReadField("wLoadedTreeGfxIndex") != enemy ||
                    native.ReadNativeByte(memory.FieldAddress("wLoadedTreeGfxIndex")) != enemy,
                    $"{game}: native credits dispatch must preserve a pending tree graphics request.");
                memory.SetWramByte(NativeCutsceneRequest.IndexAddress, previous);
                memory.SetField("wLoadedTreeGfxIndex", 0);

                void Check(string phase)
                {
                    for (int i = 0; i < 16; i++)
                        FailIf(memory.ReadWramByte(headers + i) != native.ReadNativeByte(headers + i),
                            $"{game}: {phase}, cache byte {i:x2}, clone {memory.ReadWramByte(headers+i):x2} / ROM {native.ReadNativeByte(headers+i):x2}.");
                    FailIf(memory.ReadWramByte(cursor) != native.ReadNativeByte(cursor) ||
                        memory.ReadField("wEnemyIDToLoadExtraGfx") != 0,
                        $"{game}: {phase} must leave the native cursor and clear the processed request.");
                }
            });
    }
}
