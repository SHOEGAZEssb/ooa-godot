namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMoblinFlagRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CompareMoblinFlag(root, game, batched));
    }

    private static void CompareMoblinFlag(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        bool ages = game == OracleGame.Ages;
        int room = ages ? 0x09 : 0x4b, flag = ages ? 0x1a : 0x16;
        int slot = ages ? 3 : 2, at = 0xd040 + slot * 256;
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var save = rooms.SaveData;
        var slots = session.Entities.InteractionSlots;
        var app = new ApplicationValidationFixture(root);
        var link = root._scene.Player;
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        // decompress objectGfxHeaderTable[$69/$53] to tile zero for independent OAM comparison.
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0x6b : 0xea, bank: 0,
            objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x594c : 0x4358, restoresBank: false);
        var stream = NativeObjectStreamDatabase.For(rooms.AssetRoot);
        var poses = new HashSet<int>();
        foreach (bool destroyed in new[] { false, true })
        {
            save.SetGlobalFlag(flag, destroyed);
            if (ages)
            {
                // suppress the independent defeated-Moblin script in the preceding slot.
                save.SetRoomFlag(0, room, 0x40);
                root.LoadDebugRoom(0, room);
            }
            else root._seasonsGameplay!.LoadRoom(room, 0);
            link.WarpTo(new(72, 88));
            var rom = new BraceletRom(rooms.CurrentRoom, new(72, 88), 2, 0xff, game: game);
            rom.LoadSave(save);
            rom[0xcc0a] = ages ? (byte)0x69 : (byte)0x53;
            rom[0xcd00] = 1;
            rom.ParseObjectAddress(stream.Root(0, room));
            if (!ages)
            {
                rom.LoadPaletteHeader(0x64); // Natzu Prairie BG palettes, including $dea0.
                for (int shade = 0; shade < 4; shade++) root._seasonsGameplay!.World.SpritePalettes[6, shade] = Colors.Black;
            }
            string context = $"{game} $0:${room:x2} flag destroyed={destroyed}, batch={batched}";
            FailIf(rom[at+1] != (ages ? 0x80 : 0x74) || rom[at+2] != (ages ? 1 : 0x0c) ||
                slots.Resolve(slot) is not DecorationRoomEntity { Visible: false },
                $"{context}: missing uninitialized flag in slot {slot}.");
            var initial=TasObjectSlots.Capture(session,link,true).Slots["interaction"][slot].fields;
            FailIf(!initial.TryGetValue("enabled",out var enabled)||Convert.ToInt32(enabled)!=rom[at],
                $"{context}: original pending Moblin flag allocation differs.");

            // state zero must dispatch even with ordinary interactions disabled.
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 2);
            int update = 0;
            void Compare()
            {
                rom.AdvanceInteractions(++update);
                string where = $"{context}, update {update}";
                if (!ages)
                {
                    for (int shade = 0; shade < 4; shade++)
                    {
                        int addr = 0xdef0 + 2 * shade;
                        int rgb = rom.PaletteByte(addr) | rom.PaletteByte(addr+1) << 8;
                        Color expected = new((rgb & 31) / 31f, (rgb >> 5 & 31) / 31f, (rgb >> 10 & 31) / 31f);
                        FailIf(root._seasonsGameplay!.World.SpritePalettes[6, shade] != expected,
                            $"{where}: PALH $57 OBJ6 shade {shade} differs from ROM ${rgb:x4}.");
                    }
                }
                var actor = slots.Resolve(slot) as DecorationRoomEntity;
                FailIf((actor == null) != (rom[at] == 0) || destroyed != (actor == null),
                    $"{where}: flag deletion differs.");
                if (actor == null) return;
                var physical=TasObjectSlots.Capture(session,link,true).Slots["interaction"][slot].fields;
                FailIf(!physical.TryGetValue("enabled",out var enable)||Convert.ToInt32(enable)!=rom[at],
                    $"{where}: Moblin flag retained native allocation differs.");
                foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                    FailIf(!physical.TryGetValue(field,out var draw) || Convert.ToInt32(draw)!=rom[at+offset],
                        $"{where}: Moblin flag actual {field} {draw}/{rom[at+offset]}.");
                FailIf(!actor.Visible || actor.AssetRoot != rooms.AssetRoot ||
                    actor.Position != new Vector2(rom[at+13], rom[at+11]) ||
                    rom[at+0x1a] != (ages ? 0x83 : 0x80) || actor.ZIndex != ObjectDrawPriority.FromVisible(rom[at+0x1a]) ||
                    actor.RemainingUpdates != rom[at+0x20],
                    $"{where}: position {actor.Position}, priority {actor.ZIndex}/${rom[at+0x1a]:x2}, counter {actor.RemainingUpdates}/{rom[at+0x20]}.");
                if (poses.Add(rom.Word(at+0x1e)))
                    CompareObjectPixels(game, rom, graphics, actor.CurrentTexture, actor.CurrentDrawOffset, at, where, 0);
            }
            app.Step(2, Vector2.Zero, batched: batched, afterUpdate: Compare);
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 0);
            if (!destroyed)
            {
                // changing the global flag after initialization must leave a live actor alone.
                save.SetGlobalFlag(flag);
                rom.SetNativeByte(ages ? 0xc6d3 : 0xc6cc, (byte)(rom.ReadNativeByte(ages ? 0xc6d3 : 0xc6cc) | (ages ? 4 : 0x40)));
            }
            app.Step(destroyed ? 1 : 25, Vector2.Zero, batched: batched, afterUpdate: Compare);
        }
        FailIf(poses.Count != 3, $"{game}: expected all three Moblin flag poses.");
        if (!ages) CompareMoblinFlagScroll(root._seasonsGameplay!, app, batched);
    }

    private static void CompareMoblinFlagScroll(SeasonsGameplaySession s, ApplicationValidationFixture app, bool batched)
    {
        const int at = 0xd240;
        s.Save.SetGlobalFlag(0x16, false);
        s.LoadRoom(0x4b, 0);
        s.Link.WarpTo(new(120, 88));
        var rom = new BraceletRom(s.Room, new(120, 88), 1, 0xff, game: OracleGame.Seasons);
        rom.LoadSave(s.Save);
        rom[0xcc0a] = 0x53;
        rom[0xcd00] = 1;
        var data = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
        rom.ParseObjectAddress(data.Root(0, 0x4b));
        app.Step(1, Vector2.Zero);
        rom.AdvanceInteractions(1);
        // leave the live flag outgoing, then walk back through the same prairie exit.
        foreach (bool entering in new[] { false, true })
        {
            int destination = entering ? 0x4b : 0x4c;
            s.Link.WarpTo(new(entering ? 6 : 154, 88));
            s.Link.Face(entering ? Vector2I.Left : Vector2I.Right);
            var source = s.Room;
            app.Step(1, entering ? Vector2.Left : Vector2.Right);
            rom.AdvanceInteractions(2);
            FailIf(!s.Scrolling || s.Room.Id != destination, $"Expected scroll to ${destination:x2}.");
            rom.BeginScroll();
            rom.CopyRoom(s.Room);
            rom[0xcc30] = (byte)destination;
            rom.ParseObjectAddress(data.Root(0, destination));
            var drawScroll=CreateDrawScroll(OracleGame.Seasons,source,s.Room,entering?Vector2I.Left:Vector2I.Right,new(entering?5:155,88));
            int frame = 0, last = s.Transitions.ScrollTotalFrames;
            app.Step(last + 1, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                rom.AdvanceInteractions(++frame);
                if(drawScroll[0xcd04]!=2)drawScroll.Update();
                if (frame == last) { rom.FinishScroll(); rom[0xcd00] = 1; }
                var actor = s.Entities.InteractionSlots.Resolve(2) as DecorationRoomEntity;
                // The native interaction dispatcher doesn't draw. The
                // application also runs drawAllSprites, which clears
                // outgoing visibility at the native scroll bounds.
                if (actor is not null && (rom[at] & 3) == 2 && frame != last)
                {
                    Vector2 nativePosition = new(rom[at + 0x0d], rom[at + 0x0b]);
                    rom[at + 0x1a] = NativeScrollDrawFlags(OracleGame.Seasons, rom[at], rom[at + 0x1a],
                        nativePosition, drawScroll.CameraOrigin);
                }
                FailIf((actor != null) != (rom[at] != 0) || actor != null &&
                    (actor.Visible != ((rom[at + 0x1a] & 0x80) != 0) || actor.RemainingUpdates != rom[at+0x20]),
                    $"Seasons ${destination:x2} scroll update {frame}: flag visibility {actor?.Visible}/{rom[at+0x1a]:x2}, counter {actor?.RemainingUpdates}/{rom[at+0x20]}.");
            });
        }
    }
}
