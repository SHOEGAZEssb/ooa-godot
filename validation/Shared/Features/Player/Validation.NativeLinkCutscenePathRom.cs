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
                // Compare the actual special-object dispatch (not just the
                // request routine) across a cutscene identity and its return.
                var session = root._gameplaySession!;
                player.WarpTo(new(72, 72));
                memory.SetField("wLinkIDOverride", 0);
                memory.SetWramByte(0xd001, 0);
                var dispatch = new BraceletRom(session.Rooms.CurrentRoom, player.PrecisePosition, ObjectDirection.Down, 0xff, game: game);
                dispatch.LoadSave(session.Rooms.SaveData);
                dispatch.InitializeWalkingAnimation();
                dispatch[0xd000] = 3; dispatch[0xd001] = 0;
                // Initialize the actual normal appearance on both machines
                // before issuing a setLinkIDOverride request.
                player.ClearNativeLinkRegistersForRoomLoad();
                player.RequestNativeLinkInitialization();
                player.AdvanceApplicationUpdate();
                dispatch[0xd004] = 0;
                dispatch.UpdateLinkItems(0,0);
                FailIf(!player.NativeLinkOamPublished || !player.NativeLinkVisibilityPublished ||
                    memory.ReadWramByte(0xd01a)!=dispatch[0xd01a] || memory.ReadWramByte(0xd01c)!=dispatch[0xd01c],
                    $"{game}: native normal appearance must be initialized before the pending ID override.");
                object owner = new();
                player.BeginCutsceneControl(owner: owner);
                FailIf(player.NativeDispatchId.HasValue, $"{game}: generic cutscene control does not publish an unknown ID.");
                foreach (int id in new[] { SpecialObjectId.LinkCutscene, SpecialObjectId.Link })
                {
                    player.RequestExternalNativeLinkId(owner, id, id == SpecialObjectId.LinkCutscene ? 2 : 0);
                    dispatch[address] = (byte)(0x80 | id);
                    for (int offset = 2; offset <= 5; offset++) dispatch[0xd000 + offset] = 0;
                    if (id == SpecialObjectId.LinkCutscene) dispatch[0xd002] = 2;
                    FailIf(player.NativeDispatchId != dispatch[0xd001],
                        $"{game}: externally-owned native ID request must retain its old physical identity.");
                    FailIf(player.NativeDispatchState != dispatch[0xd004] ||
                        player.NativeDispatchSubstate(dispatch[0xd004]) != dispatch[0xd005] ||
                        player.NativeDispatchSubId != dispatch[0xd002],
                        $"{game}: setLinkIDOverride publishes the actual pending state/substate/subid before the next special-object visit.");
                    if (dispatch[0xd001]==SpecialObjectId.Link)
                    {
                        var physical=TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                        foreach (var (field,offset) in new (string,int)[] { ("substate",5),("visible_flags",0x1a),("oam_flags",0x1c),("oam_flags_backup",0x1b) })
                            FailIf(!physical.fields.TryGetValue(field,out var value)||Convert.ToInt32(value)!=dispatch[0xd000+offset],
                                $"{game}: pending old normal Link must retain source {field}.");
                    }
                    if (id == SpecialObjectId.Link) player.EndCutsceneControl(owner);
                    player.ConsumeExternalNativeLinkId();
                    dispatch.UpdateLinkItems(0, 0);
                    FailIf(player.NativeDispatchId != dispatch[0xd001] || memory.ReadField("wLinkIDOverride") != dispatch[address],
                        $"{game}: originating special-object visit must consume the native identity override.");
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
                FailIf(player.NativeDispatchState != native[0xd004],
                    $"path {path}: the pending ID override clears the normal Link state immediately.");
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
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                    FailIf(!slot.fields.TryGetValue("id", out var id) || Convert.ToInt32(id) != native[0xd001],
                        $"Ages cutscene path {path} visit {updates}: live dispatch identity differs.");
                    foreach (var (field, offset) in new (string, int)[] { ("subid",2), ("var03",3), ("state",4), ("substate",5) })
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                            $"Ages cutscene path {path} visit {updates}: actual {field} publication differs.");
                    if (native[0xd004] == 1 && native[request] == 0)
                    {
                        foreach (var (field, offset) in new (string, int)[] { ("var3d",0x3d), ("angle",9), ("speed",0x10),
                            ("visible_flags",0x1a), ("oam_flags",0x1c), ("oam_flags_backup",0x1b) })
                            FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                                $"Ages cutscene path {path} visit {updates}: actual {field} publication differs.");
                    }
                    else
                        FailIf(slot.fields.ContainsKey("var3d"),
                            $"Ages cutscene path {path} visit {updates}: inactive cursor published.");
                    foreach (int offset in new[] { 8, 9, 0x10, 0x1a, 0x20, 0x21, 0x22, 0x23, 0x30, 0x31, 0x3d })
                        FailIf(memory.ReadWramByte(0xd000 + offset) != native[0xd000 + offset],
                            $"path {path}, update {updates}: ${0xd000 + offset:x4}: runtime {memory.ReadWramByte(0xd000 + offset):x2} ROM {native[0xd000 + offset]:x2}.");
                    FailIf((int)(player.PrecisePosition.Y * 256) != native.Word(0xd00a) ||
                        (int)(player.PrecisePosition.X * 256) != native.Word(0xd00c),
                        $"path {path}, update {updates}: native coordinate differs.");
                }
                FailIf(updates >= 128 || !player.AgesLinkCutscenePathActive(owner),
                    $"path {path}: normal Link override was not deferred to its next visit.");
                // Consume the actual returned identity, then execute the
                // real normal state00 and compare its retained path motion.
                native[0xd001]=0; native[request]=0;
                native.Call(0x49e4,bank:5);
                player.AdvanceApplicationUpdate();
                var handoff = TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                foreach (var (field,offset) in new (string,int)[] { ("angle",9),("speed",0x10),("visible_flags",0x1a),("collision_type",0x24) })
                    FailIf(!handoff.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[0xd000+offset],
                        $"Ages path {path} actual normal state00 handoff {field}: {value}/{native[0xd000+offset]:x2}.");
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
