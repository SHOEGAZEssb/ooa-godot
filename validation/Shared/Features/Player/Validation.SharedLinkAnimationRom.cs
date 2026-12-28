
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedScriptGroundingRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                session.Entities.Clear();
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, ObjectDirection.Left, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                var animation = LinkNativeAnimationDatabase.For(rooms.AssetRoot);
                foreach (bool pegasus in new[] { false, true })
                foreach (int mode in new[] { 0x10, 0x18 })
                {
                    player.WarpTo(new(72, 48));
                    player.SetNativeCutsceneAngle(ObjectAngle.Left);
                    // Stage a live old animation cursor and vertical state; a
                    // script grounding command restarts WALK even with Pegasus.
                    animation.Set(memory, mode); native.SetLinkAnimation(mode);
                    memory.SetWramByte(0xd020, 1); native[0xd020] = 1;
                    memory.SetField("wPegasusSeedCounter", pegasus ? (byte)0x80 : (byte)0);
                    memory.SetField("wPegasusSeedCounter", pegasus ? (byte)2 : (byte)0, 1);
                    int timer = memory.FieldAddress("wPegasusSeedCounter");
                    native.SetNativeByte(timer, memory.ReadField("wPegasusSeedCounter"));
                    native.SetNativeByte(timer + 1, memory.ReadField("wPegasusSeedCounter", 1));
                    memory.SetField("wLinkInAir", 2); native.SetNativeByte(memory.FieldAddress("wLinkInAir"), 2);
                    native[0xd009] = ObjectAngle.Left;
                    foreach (int address in new[] { 0xd00e, 0xd00f, 0xd014, 0xd015 })
                    {
                        memory.SetWramByte(address, 0xfe); native[address] = 0xfe;
                    }
                    int beforeSounds = native.Sounds.Count;
                    player.PutOnGroundForScript(); native.PutLinkOnGround();
                    foreach (int address in new[] { 0xd00e, 0xd00f, 0xd014, 0xd015, 0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031 })
                        FailIf(memory.ReadWramByte(address) != native[address],
                            $"{game}/Pegasus {pegasus}/mode ${mode:x2}: script grounding ${address:x4} {memory.ReadWramByte(address):x2}/{native[address]:x2}.");
                    FailIf(player.ObjectZFixed != 0 || player.NativePlanarAngle != native[0xd009] ||
                        memory.ReadField("wLinkInAir") != native.ReadNativeByte(memory.FieldAddress("wLinkInAir")) ||
                        memory.ReadField("wPegasusSeedCounter") != native.ReadNativeByte(timer) ||
                        memory.ReadField("wPegasusSeedCounter", 1) != native.ReadNativeByte(timer + 1) ||
                        session.Entities.ReservedPegasusDust is not null || native.Sounds.Count != beforeSounds,
                        $"{game}: scripted grounding must retain angle and seed timer without a new dust effect.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedPhysicalItemClearRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                world.Clear();
                player.WarpTo(new(72, 48));
                var pegasus = ((PlayerWorld)player.World).Satchel.Pegasus;
                var native = new BraceletRom(rooms.CurrentRoom, player.Position, ObjectDirection.Down, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                LinkNativeAnimationDatabase.For(rooms.AssetRoot).Set(memory, 0x10);
                native.InitializeWalkingAnimation();
                memory.SetWramByte(0xd020,1); native[0xd020]=1;
                memory.SetField("wPegasusSeedCounter",0x80);
                memory.SetField("wPegasusSeedCounter",0x82,1);
                int timer=memory.FieldAddress("wPegasusSeedCounter");
                native.SetNativeByte(timer,0x80); native.SetNativeByte(timer+1,0x82);
                world.RequestPegasusDust(pegasus,signal:false);
                native[0xdf00]=3; native[0xdf01]=0x1a;
                var before=player.PrecisePosition;
                player.ClearNativeItemParents(); player.DropHeldItemsForScript();
                world.ClearPhysicalPlayerItems(); player.PutOnGroundForScript();
                native.ClearPhysicalItems();
                FailIf(world.ReservedPegasusDust is not null || native[0xdf00]!=0 ||
                    !pegasus.Active || pegasus.RawCounter != (native.ReadNativeByte(timer) |
                        native.ReadNativeByte(timer+1)<<8) || player.PrecisePosition!=before,
                    $"{game}: clearAllItemsAndPutLinkOnGround must remove physical dust without clearing the seed timer or relocating Link.");
                foreach (int address in new[] {0xd020,0xd021,0xd022,0xd023,0xd030,0xd031})
                    FailIf(memory.ReadWramByte(address)!=native[address],
                        $"{game}: physical item clearance must select the original grounded WALK pose.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedLinkAnimationRom()
    {
        int comparisons = 0;
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var memory = new OracleRuntimeState(game);
            var animations = LinkNativeAnimationDatabase.For(OracleAssetPack.ForGame(game));
            var native = new LinkCollisionRom(game: game);
            // A shorter wrapper must expose backing WRAM immediately after its
            // RET, not stale instruction bytes left by a previous longer call.
            var caller = new LinkCollisionRom(bankedStack: true, game: game);
            caller[0xc124] = 0xa7;
            byte[] readCallerTail = [0xfa, 0x24, 0xc1, 0xea, 0x10, 0xc2, 0xc9];
            for (int i = 0; i < readCallerTail.Length; i++) caller[0xc300 + i] = readCallerTail[i];
            caller.Call(0xc300, bank: 0, objectOffset: 0, captureB: true, dataAddress: 0xc200);
            FailIf(caller[0xc210] != 0xf0, $"{game}: full caller must expose its live stack-restore operand.");
            caller.Call(0xc300, bank: 0);
            FailIf(caller[0xc210] != 0xa7, $"{game}: shorter native caller must not expose stale wrapper bytes.");
            var bytes = ValidationRom.LoadCleanUs(game);
            int Byte(int address) => bytes.Span[address];
            int Word(int address) => Byte(address) | Byte(address + 1) << 8;
            int graphics = 6 * 0x4000 + ((game == OracleGame.Ages ? 0x59b1 : 0x5739) & 0x3fff);
            int oams = 6 * 0x4000 + ((game == OracleGame.Ages ? 0x60a7 : 0x5d9e) & 0x3fff);
            var sprites = new PlayerSpriteLibrary(OracleAssetPack.ForGame(game));
            for (int graphic = 0; graphic < (game == OracleGame.Ages ? 256 : 248); graphic++)
            {
                int entry = graphics + graphic * 3;
                int oam = (game == OracleGame.Ages ? 0x13 : 0x12) * 0x4000 + (Word(oams + Byte(entry) * 2) & 0x3fff);
                string encoded = string.Join(';', Enumerable.Range(0, Byte(oam)).Select(part =>
                    string.Join(',', Enumerable.Range(0, 4).Select(column => Byte(oam + 1 + part * 4 + column)))));
                int tiles = Word(entry + 1) & 30;
                if (Enumerable.Range(0, Byte(oam)).Any(part => (Byte(oam + 3 + part * 4) & 0xfe) + 1 >= tiles))
                {
                    bool diagnosed = false;
                    try { animations.Graphic(graphic, 0); }
                    catch (NotSupportedException error) when (error.Message.Contains("retained OBJ tiles")) { diagnosed = true; }
                    FailIf(!diagnosed, $"{game}: graphic ${graphic:x2} must diagnose its retained OBJ dependency.");
                    continue;
                }
                var actual = animations.Graphic(graphic, 0);
                FailIf(actual.SourceOffset != (Word(entry + 1) & ~31) - 0x4000 || actual.Oam != encoded,
                    $"{game}: native Link graphic ${graphic:x2} differs from clean-ROM graphics/OAM pointers.");
                // fixed graphics below $54 ignore facing; directional graphics add it.
                if (graphic < 0x54)
                    FailIf(animations.Graphic(graphic, 3) != actual, $"{game}: fixed graphic ${graphic:x2} must ignore facing.");
                var frame = sprites.NativeFrame(graphic, 0, false);
                FailIf(!TextureHasOpaquePixel(frame.Texture), $"{game}: native Link graphic ${graphic:x2} must render its imported OAM.");
            }
            int threshold = Byte(6 * 0x4000 + ((game == OracleGame.Ages ? 0x450c : 0x4502) & 0x3fff) + SpecialObjectId.LinkCutscene);
            for (int direction = 0; direction < 4; direction++)
            foreach (int graphic in new[] { 0x54, 0x80 })
            {
                int index = graphic >= threshold ? graphic + direction : graphic;
                FailIf(animations.Graphic(graphic, direction, SpecialObjectId.LinkCutscene) != animations.Graphic(index, 0),
                    $"{game}: native cutscene graphics ${graphic:x2} direction ${direction:x2} must use source threshold ${threshold:x2}.");
            }
            int set = game == OracleGame.Ages ? 0x2b0a : 0x2a51;
            int animate = set - 0x1b;
            void Check(string context)
            {
                foreach (int address in new[] { 0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031 })
                    FailIf(memory.ReadWramByte(address) != native[address],
                        $"{game}/{context}: native animation ${address:x4}: runtime${memory.ReadWramByte(address):x2}, ROM${native[address]:x2}.");
                comparisons++;
            }
            for (int mode = 0; mode < 0x38; mode++)
            {
                animations.Set(memory, mode); native.Call(set, bank: 0, accumulator: mode); Check($"set${mode:x2}");
                for (int update = 1; update <= 640; update++)
                {
                    animations.Animate(memory); native.Call(animate, bank: 0); Check($"mode${mode:x2}/update{update}");
                }
                // SetAnimation reloads even the same mode, discarding the live cursor/counter.
                animations.Set(memory, mode); native.Call(set, bank: 0, accumulator: mode); Check($"reset${mode:x2}");
            }
            animations.Set(memory, 0x10); native.Call(set, bank: 0, accumulator: 0x10);
            memory.SetWramByte(0xd020, 0); native[0xd020] = 0;
            memory.SetWramByte(0xd030, 0x06); native[0xd030] = 0x06;
            for (int update = 0; update < 258; update++)
            {
                animations.Animate(memory); native.Call(animate, bank: 0); Check($"raw counter/mode/update{update}");
            }
            int cursor = memory.ReadWramByte(0xd022) | memory.ReadWramByte(0xd023) << 8;
            memory.SetWramByte(0xd020, 1); native[0xd020] = 1;
            memory.SetWramByte(0xd022, (byte)(cursor - 3)); native[0xd022] = (byte)(cursor - 3);
            memory.SetWramByte(0xd023, (byte)((cursor - 3) >> 8)); native[0xd023] = (byte)((cursor - 3) >> 8);
            animations.Animate(memory); native.Call(animate, bank: 0); Check("raw cursor rewind");
            byte before = memory.ReadWramByte(0xd030);
            try { animations.Set(memory, 0x38); throw new Exception("Invalid native Link mode was accepted."); }
            catch (NotSupportedException) { }
            FailIf(memory.ReadWramByte(0xd030) != before, "Unsupported Link mode must fail before native state mutation.");
            // Special-object $08 reads a different animation table even for a
            // mode number already used by ordinary Link.
            native[0xd001] = SpecialObjectId.LinkCutscene;
            foreach (int mode in new[] { 0x00, 0x01, 0x03, 0x07, 0x09, 0x0a, 0x10, 0x14 })
            {
                animations.SetSpecialObject(memory, SpecialObjectId.LinkCutscene, mode);
                native.Call(set, bank: 0, accumulator: mode);
                Check($"cutscene set${mode:x2}");
                FailIf(animations.SpecialObjectFrameIndex(memory, SpecialObjectId.LinkCutscene, mode, 32) != 0,
                    $"{game}: cutscene animation ${mode:x2} must start at the selected ROM pointer.");
                for (int update = 1; update <= 300; update++)
                {
                    animations.Animate(memory); native.Call(animate, bank: 0);
                    Check($"cutscene mode${mode:x2}/update{update}");
                }
            }
            FailIf(native.RandomUpdates != 0, "Native Link animation must not consume RNG.");
        }
        GD.Print($"Validated {comparisons} both-ROM Link animation states and all native Link graphics: all $38 modes, long-frame fallthrough, signed loops, repeated initialization and live cursor/counter/mode aliases.");

        // Ages-only INTERAC $c5 reuses the already verified special-object
        // animation machinery, including the final retained-tile Harp pose.
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            var player = root._scene.Player;
            var memory = root._gameplaySession!.Rooms.RuntimeState;
            var native = new LinkCollisionRom(game: OracleGame.Ages);
            player.BeginHarpPose();
            player.SetScriptedLinkAnimationMode(Player.NativeHarpSongAnimation);
            native.Call(0x2b0a, bank: 0, accumulator: Player.NativeHarpSongAnimation);
            for (int visit = 1; visit <= 208; visit++)
            {
                player.AdvanceHarpPose();
                native.Call(0x2aef, bank: 0);
                foreach (int address in new[] { 0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031 })
                    FailIf(memory.ReadWramByte(address) != native[address],
                        $"Scripted Harp, visit {visit}: native Link animation ${address:x4} differs.");
            }
            FailIf(player.HarpPoseFrame != 12, "Scripted Harp must reach native frame twelve before retirement.");
            player.EndHarpPose();
            player.SetScriptedLinkAnimationMode(null);
        });
    }
}
