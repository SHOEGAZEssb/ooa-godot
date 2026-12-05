using Oracle.Core;
using System.Security.Cryptography;

internal static class OpeningStoryChecks
{
    internal static void Verify(string directory)
    {
        VerifyFollowerAnimation();
        VerifyFollowerScrollPreparation();
        VerifyApproachCue(westward: false);
        VerifyApproachCue(westward: true);
        VerifyFollowerTrails();
        VerifyFollowerOwnership();
        VerifyFollowerPriority();
        VerifyRosaRoom();
        VerifyPushBody();
        VerifyCast();
        VerifyImpaEntryMusic();
        VerifyFirstApproachMusic();
        VerifyReturnScroll(Game.Ages, 0x49, 0x39, new(0x3700, 0x0600), DPad.Up, DPad.Down, 48, 41, 44, 0);
        VerifyReturnScroll(Game.Seasons, 0x97, 0x98, new(0x9700, 0x4800), DPad.Right, DPad.Left, 52, 49, 49, 5);
        VerifyScrollingCast();
        VerifyMeadowSprites();
        VerifyFloatingImages();
        VerifyDialoguePlacement();
        VerifyStagedActorOrder();
        VerifyPerformanceDialogueInput();
        VerifyLightning();

        VerifyPanoramaTransition();
        VerifyLaterStageClips(Game.Ages, 0x1d, [0x67, 0x6a, 0x75, 0x8d, 0xab, 0xb8]);
        VerifyLaterStageClips(Game.Seasons, 0x1c, [0x70, 0xd2]);

        void VerifyStagedActorOrder()
        {
            using var agesSource = Open("ages.orcp");
            using var seasonsSource = Open("seasons.orcp");
            var agesStage = RoomPresentation.Read(agesSource, Game.Ages);
            var seasonsStage = RoomPresentation.Read(seasonsSource, Game.Seasons);
            if (agesStage.Actors.Any(actor => actor.HasOamOrdering))
            {
                var crossing = agesStage.Beats.SelectMany(beat => Enumerable.Range(0, beat.Duration).Select(age => beat.Actors
                        .Select(actor => actor.At(age)).Where(pose => pose.Visible &&
                            (pose.Position.X >> 8, pose.Position.Y >> 8) == (54, 102) &&
                            pose.Actor.Anchor is StageActor.Follower or 0xfffc).ToArray()))
                    .First(actors => actors.Length == 2);
                var sorted = RoomActorPose.BackToFront(crossing).ToArray();
                Check(sorted[0].Actor.Anchor == 0xfffc && sorted[1].Actor.Anchor == StageActor.Follower &&
                      sorted[1].OamOrder < sorted[0].OamOrder && sorted[0].OamOrder < 40,
                    "Impa covers Veran at the native possession overlap, despite sharing a Y coordinate");
            }
            if (seasonsStage.Actors.Any(actor => actor.HasOamOrdering))
            {
                var collapse = seasonsStage.Beats.Single(beat => beat.Duration == 1114);
                var rocks = RoomActorPose.BackToFront(collapse.Actors.Where(actor => actor.Anchor is 0xff12 or 0xff14)
                    .Select(actor => actor.At(158))).ToArray();
                Check(rocks.Length == 2 && rocks.All(pose => pose.Visible) &&
                      rocks.Select(pose => (pose.Actor.Anchor, pose.Position.X >> 8,
                          pose.Position.Y >> 8, pose.OamOrder)).SequenceEqual(new[]
                      {
                          ((ushort)0xff14, 91, 127, (byte)8),
                          ((ushort)0xff12, 66, 122, (byte)5),
                      }), "Seasons collapse draws the lower OAM index in front, not the lower Y");
            }
        }

        void VerifyPerformanceDialogueInput()
        {
            foreach (var (game, line, prompt, art) in new[]
                     {
                         ("ages", 0x2a00, 109, "5f43b2a8d570a32789c25a47f026b6f84812cfeac0e2eeac9c81c0ffaefc0015"),
                         ("seasons", 0x0c08, 113, "7dde380f4c50f6a974ebd945df45204930a6ab954e6f741a142e24931c39d0f2"),
                     })
            {
                var sounds = new List<byte>();
                using var source = Open($"{game}-text-{line:x4}.ordg");
                var dialogue = NativeTextbox.Read(source, (byte)line, playSound: sounds.Add);
                dialogue.Open();
                for (var age = 0; age < 10; age++)
                    dialogue.Tick(false);
                sounds.Clear();
                dialogue.Tick(true);
                for (var age = 1; age < 9; age++)
                {
                    Check(!dialogue.AwaitsInput, $"{game} keeps the original automatic line transition");
                    dialogue.Tick(false);
                }
                Check(dialogue.AwaitsInput && dialogue.PublicationIndex == prompt && dialogue.ImageIndex is { } image &&
                    Convert.ToHexStringLower(SHA256.HashData(dialogue.RenderRgb(image))) == art &&
                    sounds.SequenceEqual(new byte[] { 0x66 }),
                    $"{game} stage B press stops at the original prompt, pixels, and cue");
                dialogue.Tick(false);
                Check(dialogue.PublicationIndex == prompt, $"{game} prompt waits for another press");
                dialogue.Tick(true);
                Check(dialogue.PublicationIndex != prompt, $"{game} next press advances the performance");
            }
        }

        void VerifyHeldFieldTextbox(LogicalRoomWalk walk, int age, int fieldTop, StageBackdropFrame? backdrop)
        {
            Check(walk.PresentationTextUsesField && walk.PresentationTextVisible == (age >= 2) &&
                  walk.PresentationText?.Top == fieldTop && walk.StageBackdropFrame == backdrop,
                $"original field textbox {walk.PresentationTextId:x4} at update {age}: " +
                $"room top {walk.PresentationText?.Top}, visible {walk.PresentationTextVisible}");
        }

        void VerifyFieldTextbox(LogicalRoomWalk walk, StageBackdrop backdrop, int age, Game game)
        {
            Check(walk.PresentationTextUsesField && walk.PresentationTextVisible == (age >= 2) &&
                  walk.StageUsesLiveStatusBar == (age >= 2) &&
                  walk.PresentationText is { Top: 8 } && walk.StageBackdropFrame is { } stage &&
                  stage.Artwork == backdrop && stage.Cue == backdrop.At(Math.Min(age, 7)),
                $"{game} field dialogue exposes the native HUD and text layers at update {age}");
            var cast = walk.PresentationActors.ToArray();
            if (game == Game.Ages)
            {
                var link = cast.Single(actor => actor.Actor.Anchor == StageActor.Player);
                var held = cast.Single(actor => actor.Actor.Anchor == 0xff60);
                Check(link.Position == new WalkingPosition(0x4900, 0x6700) && link.Index == (age < 5 ? 0 : 1) &&
                      held.Position == (age < 2 ? link.Position : new WalkingPosition(0x4500, 0x5900)) &&
                      held.OamOrder == (age < 3 ? 6 : 4),
                    $"Ages Link and the sword match native fixed-point motion and OBJ order at update {age}");
            }
            else
                Check(cast.Select(actor => (actor.Position.X, actor.Position.Y, actor.OamOrder)).SequenceEqual(
                      new (ushort X, ushort Y, byte Order)[] { (0x5800, 0x4800, 6), (0x4700, 0x4700, 10) }),
                    $"Seasons keeps original Link and Impa in the winter field textbox at update {age}");

            if (age is not (0 or 2 or 60))
                return;
            var hud = new byte[160 * 16 * 3];
            if (age >= 2)
            {
                var name = game.ToString().ToLowerInvariant();
                using var originalStatusBar = Open($"{name}-hud.orhb");
                var pixels = new byte[160 * 16 * 2];
                var inventory = walk.Inventory;
                StatusBarArt.Read(originalStatusBar, game).Draw(pixels, new StatusBarState(
                    walk.HudHealth, walk.Vitality.MaxHealth, walk.HudRupees,
                    inventory.B, inventory.Level(inventory.B), inventory.A, inventory.Level(inventory.A)));
                StartupClip.DecodeRgb565(pixels, hud);
            }
            else
            {
                var frame = walk.StageBackdropFrame!.Value;
                var rgb = new byte[backdrop.Width * backdrop.Height * 3];
                backdrop.CopyRgb(frame.Cue, rgb);
                for (var y = 0; y < 16; y++)
                for (var x = 0; x < 160; x++)
                {
                    var source = ((((frame.Cue.ScrollY + y) & 255) * backdrop.Width) + ((frame.Cue.ScrollX + x) & 255)) * 3;
                    rgb.AsSpan(source, 3).CopyTo(hud.AsSpan((y * 160 + x) * 3, 3));
                }
            }
            for (var channel = 0; channel < hud.Length; channel++)
                hud[channel] &= 0xf8;
            var expected = game == Game.Ages && age >= 2
                ? "a0d2466079387fa86d61536b48284ae2f7e3004c7d262c81b71e0a06de60119f"
                : "6a70bd3eb437e6525727410894787e38e1d8c1ff72c22d1e6b3fdc06390f7500";
            Check(Convert.ToHexStringLower(SHA256.HashData(hud)) == expected,
                $"{game} field dialogue status bar matches original pixels at update {age}");
        }

        void VerifyLaterStageClips(Game game, byte score, byte[] effects)
        {
            var name = game.ToString().ToLowerInvariant();
            foreach (var command in effects.Prepend(score))
            {
                using var source = Open($"{name}-sound-{command:x2}.orau");
                var clip = NativeSoundClip.Read(source, game, command);
                Check(clip.Loops == (command == score) && clip.Samples > 1024,
                    $"{game} timed command ${command:x2} has an original playable recording");
            }
        }

        void VerifyFloatingImages()
        {
            string[] original =
            [
                "7ce399ed33143613857cedf038746ab8bb3fe39506f6e5cadf1a70976ba843b9",
                "86d6bc09c8e2c44c65d35af3b918f552e4f7b295b1aa62fd28237282896c5a4d",
                "22a5d190d8fdc3c95a5f939b3a9d6082912ae7b3f4b0dc6c05ff1f272f3b2f27",
                "b12956e4cd9fc1df8041f09370e33b21891af8527e55be719f5c87f573e1dd15",
                "3ae98692dd1384d07fb266b4cfb9b32d5c61999eac181bf5ac8f9333ac908cdc",
                "c84320f9205ba64d49f7a4d2c41c666bbe1c55e7d079abce790b8163b7ecdc31",
                "0db2042136f328127933b60c3b55998e788aef167c03b4eb6e7be04be0df11aa",
                "47e124730299046dccb389c5e5584914dda0cac35f15d368656603992b858a6e",
            ];
            foreach (var game in new[] { Game.Ages, Game.Seasons })
            {
                var name = game.ToString().ToLowerInvariant();
                using var artBytes = Open($"{name}-music-note.orfi");
                using var motionBytes = Open($"{name}.orfl");
                var art = FloatingImageArtwork.Read(artBytes, game);
                Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(art.Rgba)) ==
                      "e2e430190cdfe9e495dffbf426adf48731f1d2632ee4a2f24a49d9d9e9bd57c9",
                    $"{game} actual floating note artwork");
                var motion = ActorMotion.Read(motionBytes, game);
                var key = 0;
                foreach (var phase in new[] { 0, 7, 23, 63 })
                foreach (var veer in new[] { false, true })
                {
                    var start = new WalkingPosition(0x5000, 0x4000);
                    var image = new FloatingImage(art, motion, start, veer);
                    Check(!image.Visible, $"{game} native image has no sprite until initialized");
                    image.Tick(phase);
                    Check(image.Visible && image.Position == start, $"{game} initialization holds the spawn position");
                    using var bytes = new MemoryStream();
                    using var trace = new BinaryWriter(bytes);
                    for (var age = 1; age <= 70; age++)
                    {
                        image.Tick(phase + age);
                        Check(image.Visible == (age < 70), $"{game} floating image lifetime on update {age}");
                        if (!image.Visible)
                            continue;
                        trace.Write(image.Position.Y);
                        trace.Write(image.Position.X);
                    }
                    var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes.ToArray()));
                    Check(hash == original[key++], $"{game} floating image trajectory at phase {phase}, right={veer}: {hash}");
                }
            }
        }

        void VerifyScrollingCast()
        {
            foreach (var (game, path, direction, x, y) in new[]
            {
                (Game.Ages, new byte[] { 0x49, 0x39 }, DPad.Up, 55, 12),
                (Game.Ages, new byte[] { 0x39, 0x49 }, DPad.Down, 72, 112),
                (Game.Seasons, new byte[] { 0x97, 0x98 }, DPad.Right, 142, 72),
                (Game.Seasons, new byte[] { 0x98, 0x97 }, DPad.Left, 22, 53),
            })
            {
                var name = game.ToString().ToLowerInvariant();
                using var flags = Open($"{name}.orns");
                var placements = RoomNpcSpawnCatalog.Read(flags, game);
                var walk = Build(game, path, new((ushort)(x << 8), (ushort)(y << 8)));
                walk.EnableNpcs(room => placements.In(room.Address, 0).Select(npc => new NpcDialogue(npc, null)));
                walk.SeedFollowerFixture("test");
                FollowerPose ReadLeader() => FollowerPose.At(walk.Position, walk.Facing);
                var verifiedQueue = new FollowerTrail(ReadLeader());
                for (var tick = 0; tick < 120 && walk.Scrolling is null; tick++)
                {
                    walk.Tick(direction);
                    verifiedQueue.Observe(ReadLeader());
                }
                Check(walk.Scrolling is { }, $"{game} actual edge from {path[0]:x2} to {path[1]:x2}");
                var edge = walk.Scrolling!.Value;
                var source = walk.Npcs.ToArray();
                var target = walk.IncomingNpcs.ToArray();
                var sourceHasCast = path[0] is 0x39 or 0x98;
                Check(source.Length == (sourceHasCast ? 7 : 0) && target.Length == (sourceHasCast ? 0 : 7),
                    $"{game} both NPC sets loaded before the camera moves");
                var age = walk.NpcAge;
                for (var tick = 0; tick < 60 && walk.Scrolling is not null; tick++)
                {
                    walk.Tick(direction);
                    if (walk.Scrolling is not null)
                        verifiedQueue.Observe(ReadLeader());
                    else
                        verifiedQueue.CrossScreen(ReadLeader(), edge);
                    var current = walk.RoomFollower!.Value;
                    Check(FollowerPose.At(current.Position, current.Facing) == verifiedQueue.Pose,
                        $"{game} the game continues the verified native trail at scroll update {tick}");
                    if (tick == 19)
                        Check(walk.NpcAge == age && walk.Npcs.SequenceEqual(source) && walk.IncomingNpcs.SequenceEqual(target) &&
                              walk.NpcText is null && walk.ControlsLocked, $"{game} rendering never transfers dialogue control mid-scroll");
                }
                Check(walk.Room.Address.Index == path[1] && walk.IncomingNpcs.Count == 0 &&
                      walk.Npcs.SequenceEqual(target), $"{game} promotes the same cast at handoff");
            }
        }

        void VerifyMeadowSprites()
        {
            using var castBytes = Open("ages.orns");
            var cast = RoomNpcSpawnCatalog.Read(castBytes, Game.Ages).In(new(0, 0x39), 0).ToArray();
            var singer = cast.Single(actor => actor is { X: 120, Y: 24, Text: 0 });
            VerifySprite("ages", singer, true,
                "f68c3cca875626d3d3f9e5dbd0bf9f38f4f1cdefdc3c360c3998593a97bb72a9",
                "b34ef26667f878ff143f6410113417b13ec062e26ea84649cba93603b35fd88b",
                "516191ccb098a9286a5a41add28dbc55879c92329f6e5a9f142d18ba46e91bd3");
            VerifySprite("ages", cast.Single(actor => actor.Text == 0x5705), true,
                "dfe17d436f154a54e94d49a1de887fef08c3d239486dabcb747fba6c4c917d85",
                "e7eee9a05f85ff0dbb0c298e8c08fa708aa1563944f9be4230b4e53b85986503");
            using var singerArtBytes = Open($"ages-npc-{singer.ArtworkKey}.orna");
            var singerArt = NpcIdleArtwork.Read(singerArtBytes, singer);
            Check(Enumerable.Range(0, 180).Where(tick => singerArt.FloatingImageCueAt(tick) is not null)
                    .SequenceEqual(new[] { 0, 44, 89, 134, 179 }) &&
                  singerArt.FloatingImageCueAt(0) == (-6, -4, false) &&
                  singerArt.FloatingImageCueAt(44) == (8, -4, true),
                "the singer starts with the original first note and alternates directions");
        }

        void VerifySprite(string game, NpcTalkPlacement actor, bool allPoses, params string[] nativePoses)
        {
            using var sprite = Open($"{game}-npc-{actor.ArtworkKey}.orna");
            var art = NpcIdleArtwork.Read(sprite, actor);
            var actual = art.Poses.Select(pose =>
            {
                var pixels = pose.ToArray();
                // Compare native RGB555 values, independently of RGB888 conversion.
                for (var index = 0; index < pixels.Length; index++)
                    if ((index & 3) != 3)
                        pixels[index] &= 0xf8;
                return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pixels));
            }).ToHashSet();
            Check((!allPoses || art.Poses.Count == nativePoses.Length) && actual.IsSupersetOf(nativePoses),
                $"{game} actual PPU sprites at ({actor.X}, {actor.Y})");
        }

        void VerifyDialoguePlacement()
        {
            foreach (var (asset, text, playerX) in new[]
            {
                ("ages-npc-0039-2510-4868", (byte)0x10, (ushort)0x5b00),
                ("seasons-npc-0098-0c02-4974", (byte)0x02, (ushort)0x6700),
            })
            {
                for (var speed = 0; speed < 5; speed++)
                {
                    var suffix = speed == 2 ? "" : $"-speed-{speed}";
                    using var file = Open(asset + suffix + ".ordg");
                    var box = NativeTextbox.Read(file, text);
                    Check(box.FollowsPlayer && box.WorldPosition(new(playerX, 0x4700), default) == (8, 80) &&
                          box.WorldPosition(new(playerX, 0x4800), default) == (8, 8),
                        $"{asset} uses the native one-pixel upper/lower threshold at message speed {speed}");
                    Check(box.WorldPosition(new(playerX, 0x4b00), new(3, 4)) == (5, 84) &&
                          box.WorldPosition(new(playerX, 0x4c00), new(3, 4)) == (5, 12),
                        $"{asset} thresholds in camera space and snaps to the background grid");
                }
            }
        }

        void VerifyPanoramaTransition()
        {
            foreach (var game in new[] { Game.Ages, Game.Seasons })
            {
                var ages = game == Game.Ages;
                var prefix = game.ToString().ToLowerInvariant();
                using var pack = Open($"{prefix}.orcp");
                var presentation = RoomPresentation.Read(pack, game);
                var timeline = new PanoramaTimeline(presentation);
                var cues = new List<int>();
                var colors = new List<int>();
                var illustrations = new List<int>();
                var exit = new List<int>();
                var done = false;
                for (var age = 0; age < 700; age++)
                {
                    done = timeline.Advance(aPressed: false);
                    if (timeline.SoundCue == 0x55)
                        cues.Add(age);
                    if (age <= presentation.FullColor)
                    {
                        colors.Add((int)MathF.Round(timeline.Frame.White * 31));
                        if (timeline.Frame.ShowIllustration)
                            illustrations.Add(age);
                    }
                    if (done)
                        break;
                    if (cues.Count == 2)
                        exit.Add((int)MathF.Round(timeline.Frame.White * 31));
                }
                Check(done && cues.SequenceEqual(ages ? new[] { 1, 622 } : new[] { 12, 634 }),
                    $"{game} panorama plays two original cues on entrance and first exit update");
                if (presentation.PanoramaPrelude.Length != 0)
                {
                    int[] room = ages ? [0, 0, .. Enumerable.Repeat(31, 10)]
                        : [.. Enumerable.Range(0, 11).Select(i => i * 3), 30, .. Enumerable.Repeat(31, 12)];
                    int[] illustration = [31, 27, 24, 21, 18, 15, 12, 9, 6, 3, 0];
                    Check(colors.SequenceEqual(room.Concat(illustration)) && illustrations.SequenceEqual(Enumerable.Range(room.Length, 11)),
                        $"{game} switches from the native room fade to the five-bit illustration palette");
                }
                if (presentation.PanoramaReturnHold.HasValue)
                    Check(exit.SequenceEqual(new[] { 0, 1, 4, 7, 10, 13, 16, 19, 22, 25, 28 }),
                        $"{game} illustration closes on the original palette steps");
            }
        }

        void VerifyPanoramaReload(RoomPresentation scene, IReadOnlyList<int> observed, IReadOnlyList<int> backgroundReset, int originalHold)
        {
            if (!scene.PanoramaReturnHold.HasValue)
                return;
            int[] expected = [.. Enumerable.Repeat(31, originalHold), 27, 24, 21, 18, 15, 12, 9, 6, 3];
            Check(observed.SequenceEqual(expected) && backgroundReset.SequenceEqual(new[] { originalHold }),
                "the room restarts tile animation on the first colored update after reloading");
        }

        void VerifyLightning()
        {
            using var agesSource = Open("ages.orlt");
            using var seasonsSource = Open("seasons.orlt");
            var ages = SceneLightningArtwork.Read(agesSource, Game.Ages);
            var seasons = SceneLightningArtwork.Read(seasonsSource, Game.Seasons);
            Check(ages.Frames.Count == 9 && ages.Frames.Zip(seasons.Frames).All(pair => pair.First.SequenceEqual(pair.Second)),
                "both ROMs share the same nine lightning poses");
            var ageStrike = new SceneLightningStrike(ages, new(40, 36, 4));
            var seasonStrike = new SceneLightningStrike(seasons, new(136, 120, 4));
            byte ageCues = 0x10, seasonCues = 0x10;
            int[] stamps = [2, 3, 4, 5, 6, 8, 10, 14, 18];
            for (var age = 1; age <= 22; age++)
            {
                ageCues = ageStrike.Advance(ageCues);
                seasonCues = seasonStrike.Advance(seasonCues);
                int? expected = age is < 2 or >= 22 ? null : Array.FindLastIndex(stamps, start => start <= age);
                Check(ageStrike.Frame == expected && seasonStrike.Frame == expected &&
                      ageStrike.Complete == (age == 22) && seasonStrike.Complete == (age == 22),
                    $"both lightning clocks match native age {age}");
                Check(ageCues == (age < 3 ? 0x10 : 255) && seasonCues == (age < 3 ? 0x10 : 0x14),
                    $"the shared strike applies its original game cue policy at {age}");
            }
        }

        void VerifyFollowerTrails()
        {
            foreach (var game in new[] { Game.Ages, Game.Seasons })
            {
                using var file = Open($"{game.ToString().ToLowerInvariant()}.orft");
                using var records = new BinaryReader(file);
                Check(records.ReadBytes(5).AsSpan().SequenceEqual("ORFT\x02"u8) &&
                      records.ReadByte() == (byte)game, $"{game} native follower trace format");
                var total = records.ReadUInt16();
                Check(total == 395, $"{game} native follower trace count");
                var follower = new RoomFollowerSession();
                for (var index = 0; index < total; index++)
                {
                    var op = records.ReadByte();
                    var leader = new FollowerPose(records.ReadByte(), records.ReadByte(), records.ReadByte());
                    var expected = new FollowerPose(records.ReadByte(), records.ReadByte(), records.ReadByte());
                    if ((index == 0 && op == 0) || op == 6)
                        follower.BeginFollowing("native", leader);
                    else if (op == 1)
                        follower.Observe(leader);
                    else if (op is >= 2 and <= 5)
                        follower.CrossScreen(leader, (ScreenEdge)(op - 2));
                    else
                        throw new InvalidDataException("Invalid follower sample.");
                    var actor = follower.Current!.Value;
                    var actual = FollowerPose.At(actor.Position, actor.Facing);
                    Check(actor.Following && actual == expected,
                        $"{game} exact session follower position and facing at update {index}: {actual}/{expected}");
                }
                Check(records.BaseStream.ReadByte() == -1, $"{game} complete native follower data");
            }
        }

        void VerifyFollowerAnimation()
        {
            foreach (var (game, key) in new[] { (Game.Ages, "006a-3848"), (Game.Seasons, "0177-4848") })
            {
                var name = game.ToString().ToLowerInvariant();
                using var artwork = Open($"{name}-follower-{key}.orfa");
                var rig = FollowerArtwork.Read(artwork);
                var cadence = rig.Cadence ?? throw new InvalidDataException("Regenerate the follower motion artwork.");
                using var native = new BinaryReader(Open(name + ".orfm"));
                Check(native.ReadBytes(5).AsSpan().SequenceEqual("ORFM\x01"u8) &&
                    native.ReadByte() == (byte)game, $"{game} original follower animation sample header");
                var count = native.ReadUInt16();
                Check(count == 113, $"{game} original follower animation sample length");
                var loops = Enumerable.Range(0, 4).Select(_ => (Length: native.ReadByte(), Loop: native.ReadByte())).ToArray();
                var follower = new RoomFollowerSession();
                follower.BindCadence(key, cadence);
                follower.BeginFollowing(key, new(72, 72, 0));
                for (var index = 0; index < count; index++)
                {
                    follower.Observe(new(native.ReadByte(), native.ReadByte(), native.ReadByte()));
                    var position = new FollowerPose(native.ReadByte(), native.ReadByte(), native.ReadByte());
                    var facing = native.ReadByte();
                    var phase = native.ReadByte();
                    var frame = follower.Current!.Value;
                    var (length, loop) = loops[facing];
                    var actual = frame.AnimationAge < length ? frame.AnimationAge : loop + (frame.AnimationAge - loop) % (length - loop);
                    Check(FollowerPose.At(frame.Position, frame.Facing) == position && frame.PoseFacing == facing && actual == phase,
                        $"{game} native ordinary follower step {index}, phase {actual}/{phase}");
                }
                Check(native.BaseStream.ReadByte() == -1, $"{game} complete native follower appearance trace");
            }
        }

        void VerifyFollowerScrollPreparation()
        {
            const string key = "006a-3848";
            using var artwork = Open($"ages-follower-{key}.orfa");
            var cadence = FollowerArtwork.Read(artwork).Cadence ?? throw new InvalidDataException("Missing native follower clock.");
            var walk = Build(Game.Ages, [0x49, 0x39], new(0x3700, 0x2700));
            using var timings = Open("ages.orht");
            walk.EnableOpeningScrollTimings(RoomScrollTimings.Read(timings, Game.Ages));
            walk.EnableFollowerCadence(key, cadence);
            walk.BeginFollower(key);
            for (var update = 0; update < 80 && walk.Scrolling is null; update++)
                walk.Tick(DPad.Up);
            var entry = walk.RoomFollower!.Value;
            Check(walk.Scrolling == ScreenEdge.Up && entry.PoseFacing == 0, "ordinary approach into the original meadow");
            for (var age = 1; age <= 4; age++)
            {
                walk.Tick(DPad.None);
                var frame = walk.RoomFollower!.Value;
                Check(frame.Following && frame.Position == entry.Position && frame.AnimationAge == entry.AnimationAge + (age < 4 ? 0 : 2),
                    $"follower stays visible and advances only on the original preparation update: {age}");
            }
        }

        static void VerifyFollowerPriority()
        {
            foreach (var (link, follower, height, behind) in new (int, int, int, bool)[]
                     {
                         (64, 64, 0, true), (64, 75, 0, true), (64, 76, 0, false),
                         (253, 5, 0, true), (253, 8, 0, true), (253, 9, 0, false),
                         (64, 90, 1, true), (64, 90, 16, true), (64, 90, 17, false), (64, 90, 0xff, false),
                     })
            {
                var actor = new RoomFollowerFrame("follower", new(0, (ushort)(follower << 8)), 0, 0, true,
                    unchecked((short)(height << 8)));
                Check(actor.IsBehindLink(new(0, (ushort)(link << 8))) == behind,
                    $"native follower priority at Link y={link}, follower y={follower}, height={height}");
            }
        }

        void VerifyFollowerOwnership()
        {
            var follower = new RoomFollowerSession();
            var initial = new WalkingPosition(0x4823, 0x4845);
            follower.AdmitStaged("actor", initial, 0);
            Check(!follower.TrySuspendForScene(2), "a scene cannot take the same follower twice");
            follower.PoseStaged(initial, 2, 12, -0x120);
            follower.ResumeFollowing(new(72, 72, 1));
            Check(follower.Current == new RoomFollowerFrame("actor", initial, 1, 0, true),
                "returning the actor to its trail keeps the native fractional bytes");
            Check(follower.TrySuspendForScene(3), "taking the follower clears the trail atomically");
            var staged = follower.Current;
            follower.Observe(new(110, 75, 2));
            follower.CrossScreen(new(110, 118, 0), ScreenEdge.Down);
            Check(staged == follower.Current && follower.Current is { Following: false, Facing: 3, AnimationAge: 0 },
                "leader motion and scroll do not write to a staged follower");
            follower.PoseStaged(new(0x6023, 0x5645), 2, 3);
            follower.ResumeFollowing(new(82, 71, 0));
            Check(follower.Current is { Following: true, Position: { X: 0x5223, Y: 0x4745 } },
                "the scene returns one actor to a freshly seeded stage-to-trail handoff");
            follower.Release();
            follower.Observe(new(90, 71, 1));
            Check(follower.Current is null, "released followers cannot be revived by movement");
        }

        void VerifyRosaRoom()
        {
            const string key = "0177-4848";
            using var poses = Open($"seasons-follower-{key}.orfa");
            var rig = FollowerArtwork.Read(poses);
            Check(rig.Poses.All(direction => direction.Any(pose => pose.Any(value => value != 0))),
                "Seasons actual Rosa date sprites from the original companion initialization");

            // This isolates the native room and actor after the date gate;
            // it does not pretend the Ribbon trade is implemented.
            var walk = Build(Game.Seasons, [0x77], new(0x4800, 0x4800), group: 1);
            walk.BeginFollower(key);
            var expected = new FollowerTrail(FollowerPose.At(walk.Position, walk.Facing));
            for (var i = 0; i < 36; i++)
            {
                walk.Tick(i < 30 ? DPad.Right : DPad.None);
                expected.Observe(FollowerPose.At(walk.Position, walk.Facing));
                var recorded = walk.RoomFollower!.Value;
                Check(recorded.ArtworkKey == key && FollowerPose.At(recorded.Position, recorded.Facing) == expected.Pose,
                    $"Seasons date follower consumes the imported collision-clamped room movement {i}");
            }
            Check((walk.Position.X >> 8) > 85 && walk.RoomFollower is { Following: true, Facing: 1 } companion &&
                  companion.Position.X < walk.Position.X, "Seasons Rosa follows actual room movement instead of only a synthetic input trace");

        }

        void VerifyPushBody()
        {
            using var source = Open("ages.orpo");
            var episode = RoomPushEpisode.Read(source, Game.Ages);
            if (episode.Motions.SingleOrDefault(item => item.Kind == PushSceneMotionKind.NativeApproach) is
                { Kind: PushSceneMotionKind.NativeApproach } approach)
            {
                using var motionBytes = Open("ages.orfl");
                var motion = ActorMotion.Read(motionBytes, Game.Ages);
                foreach (var (origin, updates, expected) in new[]
                         {
                             (new WalkingPosition(0x8100, 0x5680), 26, "6768d021fbb8a4856c1214cb2139b912ddd7238de980eeb40be3aa98d3ca02c8"),
                             (new WalkingPosition(0x8100, 0x4a80), 25, "6469cc74da86ac0143128e6e4d98957fd321ac3637de4c69ddfa1b97fab93e3d"),
                         })
                {
                    var position = origin;
                    using var trace = new MemoryStream();
                    using var writer = new BinaryWriter(trace);
                    for (var tick = 0; tick < updates; tick++)
                    {
                        var moved = motion.Approach(position, new((ushort)(approach.X << 8), (ushort)(approach.Y << 8)),
                            (byte)approach.Speed, approach.ArrivalRadius);
                        position = moved.Position;
                        writer.Write(position.X);
                        writer.Write(position.Y);
                        writer.Write(moved.Arrived);
                    }
                    Check(Convert.ToHexStringLower(SHA256.HashData(trace.ToArray())) == expected,
                        $"Impa's original fixed-point approach from {origin}");
                }
            }
            foreach (var (direction, x, target, nativeTrace) in new[]
                     {
                         (ScreenEdge.Right, 40, 72, "64bd3f9fa3733d29e34f31d19213c63ec2ee1c302b0f2772ed0e547451a97728"),
                         (ScreenEdge.Left, 72, 40, "4a9b363fe151cc15764901d5a36a8db280eca5b392c452753a6e855f8a6728b4"),
                     })
            {
                if (episode.PlayerAnimation is { } animation)
                {
                    var rest = direction == ScreenEdge.Right ? 236 : 266;
                    for (var age = 1; age <= rest; age++)
                    {
                        var slideAge = Math.Min(age, 64);
                        var expected = age == rest ? new PushPlayerPose(2, 0, false)
                            : new PushPlayerPose((int)direction, slideAge == 1 ? 0 : 1 - (slideAge - 2) / 6 % 2, true);
                        Check(animation.At(direction, age, 64) == expected, $"original {direction} push sprite at {age}");
                    }
                }
                var body = new ScriptedPushBody(episode.Body);
                var contact = new WalkingPosition((ushort)(x << 8), 0x2700);
                var button = BlockPushRule.Button(direction);
                for (var i = 0; i < 10; i++)
                    Check(!body.TryPress(contact, button, (int)direction, itemHeld: false, allowed: true) && body.Pressing,
                        "partial pressure does not move the body");
                Check(!body.TryPress(contact, button, (int)direction, itemHeld: true, allowed: true) && !body.Pressing,
                    "holding an item resets native object pressure");
                for (var i = 1; i <= 20; i++)
                    Check(body.TryPress(contact, button, (int)direction, itemHeld: false, allowed: true) == (i == 20),
                        $"Ages native pressure reaches {direction} threshold exactly");
                var pusher = contact;
                using var pushTrace = new MemoryStream();
                using var samples = new BinaryWriter(pushTrace);
                for (var i = 1; i <= 64; i++)
                {
                    pusher = body.AdvanceWithPusher(pusher);
                    samples.Write(body.Position.X);
                    samples.Write(body.Position.Y);
                    samples.Write(pusher.X);
                    samples.Write(pusher.Y);
                    var sign = direction == ScreenEdge.Right ? 1 : -1;
                    var expected = (56 << 8) + sign * i * 0x40;
                    Check((i == 64 || body.Position == new WalkingPosition((ushort)expected, 0x2600)) &&
                           body.Phase == (i == 64 ? PushBodyPhase.Settled : PushBodyPhase.Sliding),
                        $"Ages native {direction} stone advances a quarter pixel at update {i}");
                }
                if (episode.Body.NativePusherStep != 0)
                    Check(Convert.ToHexStringLower(SHA256.HashData(pushTrace.ToArray())) == nativeTrace,
                        $"Ages {direction} stone and Link positions agree for all 64 updates");
                Check(body.Position.X >> 8 == target, "Ages native destination for the chosen face");
            }
        }

        void VerifyApproachCue(bool westward)
        {
            using var source = Open("ages.orac");
            var cue = RoomApproachCue.Read(source, Game.Ages).Single();
            Check(cue == new RoomApproachCue(new(0, 0x7a), ScreenEdge.Up, 7, 0x40, 0x0100, 30, 8),
                "Ages native edge trigger");
            // The original Help cue enters its first input gate at five
            // distinct ages; holding north never dismisses it before that gate.
            int[] helpGate = [71, 51, 41, 31, 21];
            for (var speed = 0; !westward && speed < helpGate.Length; speed++)
            {
                var approach = Build(Game.Ages, [0x7a], new(0x4800, 0x0600));
                var suffix = speed == 2 ? "" : $"-speed-{speed}";
                approach.EnableApproachCues([cue], id =>
                {
                    using var bytes = Open($"ages-text-{id:x4}{suffix}.ordg");
                    return NativeTextbox.Read(bytes, (byte)id);
                });
                approach.Tick(DPad.Up);
                for (var tick = 0; tick <= helpGate[speed] && approach.ApproachText is { AwaitsInput: false }; tick++)
                    approach.Tick(DPad.Up);
                Check(approach.ApproachText is { AwaitsInput: true } box && box.PublicationIndex == helpGate[speed],
                    $"Ages original Help message speed {speed}");
            }
            var walk = Build(Game.Ages, [0x8a, 0x7a, 0x6a, 0x5a, 0x59, 0x49, 0x39], new(0x4800, 0x3800));
            using var castBytes = Open("ages.orns");
            var cast = RoomNpcSpawnCatalog.Read(castBytes, Game.Ages);
            walk.EnableNpcs(ground => cast.In(ground.Address, walk.RoomFlagsAt(ground.Address)).Select(placement =>
            {
                NativeTextbox? text = placement.Text == 0 ? null
                    : NativeTextbox.Read(Open($"ages-npc-{placement.ArtworkKey}.ordg"), (byte)placement.Text);
                var alternative = placement.CueDialogue?.Text;
                var cueText = alternative is ushort line
                    ? NativeTextbox.Read(Open($"ages-text-{line:x4}.ordg"), (byte)line) : null;
                return new NpcDialogue(placement, text, cueText: cueText);
            }), retainCues: cast.RetainsCues);
            walk.EnableApproachCues([cue], id => NativeTextbox.Read(Open($"ages-text-{id:x4}.ordg"), (byte)id));
            using var arrivalPack = Open("ages.orar");
            using var fontPack = Open("ages.ornf");
            var font = DialogueFont.Read(fontPack, Game.Ages);
            walk.EnableArrivalCues(RoomArrivalCue.Read(arrivalPack, Game.Ages), id => NativeTextbox.Read(
                Open($"ages-text-{id:x4}-name-3.ordg"), (byte)id, font, "Tim"));
            for (var i = 0; i < 250 && walk.ApproachText is null; i++)
                walk.Tick(DPad.Up);
            Check(walk.Room.Address == cue.Room && walk.ApproachText is not null &&
                  walk.Position == new WalkingPosition(0x4800, 0x0600) && walk.ControlsLocked &&
                  walk.CompletedCrossings == 1, "Ages walks through the actual different-tileset transition and waits at y=6");
            for (var i = 0; i < 200 && walk.ApproachText is not null; i++)
                walk.Tick(DPad.None, i % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.ApproachText is null && (walk.RoomFlags & 0x40) == 0, "Ages closes dialogue before the scripted hold");
            for (var i = 0; i < 30; i++)
            {
                Check(walk.Position == new WalkingPosition(0x4800, 0x0600), "Ages native post-dialogue hold");
                walk.Tick(DPad.None);
            }
            for (var i = 0; i < 90 && walk.Room.Address == cue.Room; i++)
                walk.Tick(DPad.None);
            Check(walk.Room.Address == new LayoutAddress(0, 0x6a) &&
                  walk.Position == new WalkingPosition(0x4800, 0x7600) &&
                  (walk.RoomFlagsAt(cue.Room) & 0x40) != 0, "Ages one-time cue automatically walks and scrolls north");
            var departures = walk.Npcs.Select(npc =>
            {
                var placement = npc.Placement;
                using var artwork = Open($"ages-npc-{placement.ArtworkKey}.orna");
                return (placement, art: NpcIdleArtwork.Read(artwork, placement));
            }).Where(actor => actor.art.CastCue != 0).OrderBy(actor => (actor.placement.Y, actor.placement.X)).ToArray();
            Check(departures.Length == 3, "Ages imports all three staged Octorok animations");
            HashSet<int>[] idle = [[], [], []], fleeing = [[], [], []];
            int[] movementStart = [100, 80, 110], disappearance = [112, 103, 133];
            var castSounds = new List<(int Update, byte Command)>();
            for (var i = 0; i < 360 && walk.ArrivalText is null; i++)
            {
                walk.Tick(DPad.None);
                if (walk.ArrivalCastCueAge(departures[0].art.CastCue) is int audioAge)
                    castSounds.AddRange(walk.Audio.Effects.Select(command => (audioAge, command)));
                for (var role = 0; role < departures.Length; role++)
                {
                    var (_, art) = departures[role];
                    var since = walk.ArrivalCastCueAge(art.CastCue);
                    if (since == 0 && role == 0)
                        Check(walk.NpcAge == 133 && walk.Position == new WalkingPosition(0x4800, 0x4800),
                              "Ages arrival path cues the Octoroks when Link reaches Impa");
                    var sample = art.At(walk.NpcAge - 2, since);
                    if (since is null)
                    {
                        idle[role].Add(sample!.Value.Index);
                        continue;
                    }
                    var distance = 3 * Math.Max(0, since.Value - movementStart[role]);
                    Check((sample is null) == (since >= disappearance[role]), $"Ages Octorok {role} leaves native screen bounds");
                    if (sample is not { } pose)
                        continue;
                    Check(pose.OffsetX == (role == 1 ? -distance : 0) && pose.OffsetY == (role == 1 ? 0 : -distance),
                        $"Ages Octorok {role} winds up before sprinting and follows its native escape direction");
                    if (since >= 20)
                    {
                        Check(!idle[role].Contains(pose.Index), $"Ages Octorok {role} turns before running");
                        fleeing[role].Add(pose.Index);
                    }
                }
            }
            Check(idle.Concat(fleeing).All(frames => frames.Count > 1),
                "Ages Octoroks animate before the cue and after the turn");
            Check(castSounds.SequenceEqual([(0, (byte)0x50), (80, (byte)0x51), (100, (byte)0x51), (110, (byte)0x51)]),
                "Ages opening scene plays the original approach and three Octorok sound cues once");
            Check(walk.ArrivalText is not null && walk.ControlsLocked && walk.Facing == 0 &&
                  walk.Position == new WalkingPosition(0x4800, 0x4800), "Ages entry scene walks to the original named conversation");
            for (var i = 0; i < 2000 && walk.ArrivalText is not null; i++)
                walk.Tick(DPad.None, i % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.ArrivalText is null && walk.RoomFollower is null,
                "Ages keeps the original pause after Impa speaks");
            for (var i = 0; i < 30; i++)
                walk.Tick(DPad.None);
            Check(walk.RoomFollower is null && (walk.RoomFlags & 0x40) == 0,
                "Ages does not replace Impa during the scripted pause");
            for (var i = 0; i < 40 && walk.RoomFollower?.Following != true; i++)
                walk.Tick(DPad.None);
            Check(walk.RoomFollower is { Following: true, Facing: 0 } follower &&
                  FollowerPose.At(follower.Position, follower.Facing) == FollowerPose.At(walk.Position, walk.Facing) &&
                  (walk.RoomFlags & 0x40) != 0,
                "Ages initial follower attaches at the original story handoff");
            var handoffPosition = walk.RoomFollower!.Value.Position;
            using var followerArt = Open($"ages-follower-{walk.RoomFollower.Value.ArtworkKey}.orfa");
            var rig = FollowerArtwork.Read(followerArt);
            Check(rig.Poses.All(poses => poses.Count(visible => visible.Any(pixel => pixel != 0)) > 1),
                "Ages actual Impa walking poses are imported in all four directions");

            for (var i = 0; i < 100 && (walk.Position.X >> 8) > 20; i++)
                walk.Tick(DPad.Left);
            Check(walk.RoomFollower is { Following: true, Facing: 3 } onFoot &&
                  (onFoot.Position.X >> 8) - (walk.Position.X >> 8) == 16 &&
                  (onFoot.Position.Y >> 8) == (walk.Position.Y >> 8) &&
                  (onFoot.Position.Y & 0xff) == (handoffPosition.Y & 0xff),
                "Ages follower visibly trails by 16 native changes");
            for (var i = 0; i < 190 && walk.Room.Address.Index == 0x6a; i++)
                walk.Tick(DPad.Up);
            Check(walk.Room.Address == new LayoutAddress(0, 0x5a) && walk.RoomFollower is { Following: true } followed &&
                  (followed.Position.X >> 8) == (walk.Position.X >> 8) && (followed.Position.Y >> 8) - (walk.Position.Y >> 8) == 16 &&
                  (followed.Position.Y & 0xff) == (handoffPosition.Y & 0xff),
                "Ages native north crossing reseeds the same follower behind the entry edge");
            using var episodeBytes = Open("ages.orpo");
            var episode = RoomPushEpisode.Read(episodeBytes, Game.Ages);
            using var actorMotion = Open("ages.orfl");
            walk.EnablePushEpisode(episode, episode.TextIds.Distinct().ToDictionary(id => id,
                id => NativeTextbox.Read(Open($"ages-text-{id:x4}.ordg"), (byte)id)), ActorMotion.Read(actorMotion, Game.Ages));

            void Reach(DPad direction, Func<bool> reached, string path)
            {
                for (var tick = 0; tick < 180 && !reached(); tick++)
                    walk.Tick(direction);
                Check(reached(), $"{path}: {walk.Room.Address} {walk.Position}");
            }

            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 88, "Ages actual left-branch route to the stone");
            Reach(DPad.Left, () => walk.Room.Address.Index == 0x59 && walk.Position.X >> 8 <= 129, "Ages westward crossing into the stone room");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 79, "Ages steps into the original approach band");
            Reach(DPad.Left, () => walk.RoomFollower?.Following == false, "Ages original encounter bounds start the shared interpreter");
            Check(walk.Audio.Effects.SequenceEqual(new byte[] { 0x50 }), "Impa's original stone alert issues its clink on arrival");
            var sceneLines = new List<ushort>();
            var checkReactionPoses = episode.Motions.Any(item => item.Kind == PushSceneMotionKind.HopHoldingPose);
            var (raised, landed, arrived, raisedAgain, landedAgain) = (-1, -1, -1, -1, -1);
            for (var tick = 0; tick < 2600; tick++)
            {
                walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                if (walk.RoomFollower is { } reacting)
                {
                    if (checkReactionPoses)
                    {
                        var update = tick + 1;
                        var sinceApproach = arrived < 0 ? -1 : update - arrived;
                        // The original animation counter advances while grounded and holds while airborne.
                        var age = update <= 30 ? update : update <= 59 ? 30 : update <= 70 ? Math.Min(update - 29, 40)
                            : sinceApproach is >= 1 and <= 30 ? sinceApproach
                            : sinceApproach is >= 31 and <= 97 ? Math.Min(sinceApproach - 1, 60) : -1;
                        Check(age < 0 || reacting.AnimationAge == age, $"original actor animation age at {update}: {reacting.AnimationAge} != {age}");
                    }
                    if (reacting.Elevation < 0 && raised == -1)
                        raised = tick + 1;
                    else if (reacting.Elevation == 0 && raised >= 0 && landed == -1)
                        landed = tick + 1;
                    if ((reacting.Position.X >> 8, reacting.Position.Y >> 8) == (56, 56) && arrived == -1)
                        arrived = tick + 1;
                    if (reacting.Elevation < 0 && arrived >= 0 && raisedAgain == -1)
                        raisedAgain = tick + 1;
                    else if (reacting.Elevation == 0 && raisedAgain >= 0 && landedAgain == -1)
                        landedAgain = tick + 1;
                }
                if (walk.PushSceneTextId is { } line && (sceneLines.Count == 0 || sceneLines[^1] != line))
                    sceneLines.Add(line);
                if (sceneLines.Count == 5 && !walk.ControlsLocked)
                    break;
            }
            Check(sceneLines.SequenceEqual(new ushort[] { 0x0104, 0x0105, 0x0106, 0x0107, 0x0108 }) &&
                  !walk.ControlsLocked && walk.Position == new WalkingPosition(0x3800, 0x4800),
                $"the native dialogue sequence gates the usable stone: {string.Join(",", sceneLines)} {walk.Position}");
            if (episode.Motions.Any(item => item.Kind == PushSceneMotionKind.NativeApproach))
                Check((raised, landed, raisedAgain - arrived, landedAgain - arrived) == (31, 59, 62, 86),
                    $"Impa's original two hop windows: {raised}/{landed}/{arrived}/{raisedAgain}/{landedAgain}");
            if (episode.IdleTalk is { } talk)
            {
                Check(talk == new PushActorTalk(6, 6, 0x010b), "Impa uses the original generic NPC script");
                Reach(DPad.Left, () => walk.Position == new WalkingPosition(0x1800, 0x4800), "Link approaches below the stationary actor");
                walk.Tick(DPad.None, ItemButtons.A);
                Check(walk.NpcText is null, "facing away from Impa cannot start the conversation");
                for (var tick = 0; tick < 24; tick++)
                    walk.Tick(DPad.Up);
                Check(walk.Position == new WalkingPosition(0x1800, 0x4400), "Impa is solid at the ROM's original contact point");
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    walk.Tick(DPad.None, ItemButtons.A);
                    Check(walk.NpcTextId == talk.Text && walk.ControlsLocked && walk.PushSceneText is null,
                        "the ordinary A-button conversation opens and repeats while Impa waits");
                    for (var tick = 0; tick < 1000 && walk.NpcText is not null; tick++)
                        walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.None : ItemButtons.A);
                    Check(walk.NpcText is null, "the native conversation finishes without advancing the push script");
                    walk.Tick(DPad.None);
                }
                Reach(DPad.Down, () => walk.Position == new WalkingPosition(0x1800, 0x4800), "Link can walk away after the conversation");
                Reach(DPad.Right, () => walk.Position == new WalkingPosition(0x3800, 0x4800), "Link returns to the stone");
            }
            if (episode.ExitGuard is { } guard)
            {
                Check(guard == new PushExitGuard(150, 118, 0x010a), "Impa's original held-input boundaries");
                foreach (var (outward, back, expected, updates) in new[]
                         {
                             (DPad.Down, DPad.Up, new WalkingPosition(0x3800, 0x7600), 46),
                             (DPad.Right, DPad.Left, new WalkingPosition(0x9600, 0x4800), 94),
                         })
                {
                    for (var tick = 1; tick <= updates; tick++)
                    {
                        walk.Tick(outward);
                        Check((walk.PushSceneTextId == guard.Text) == (tick == updates), "original exit-warning timing");
                    }
                    Check(walk.Position == expected && walk.Room.Address == episode.Room && walk.ControlsLocked
                        && walk.ScenePushBody?.Phase == PushBodyPhase.Still, "the native warning interrupts departure, not the active push");
                    for (var tick = 0; tick < 1000 && walk.PushSceneText is not null; tick++)
                        walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                    Check(walk.PushSceneText is null && walk.PushSceneTextId is null, "the warning does not close the scene interpreter");
                    Reach(back, () => walk.Position == new WalkingPosition(0x3800, 0x4800), "Link can return to the stone");
                }
            }
            var push = westward ? ScreenEdge.Left : ScreenEdge.Right;
            Reach(westward ? DPad.Right : DPad.Left, () => walk.Position.X >> 8 == (westward ? 72 : 40),
                "Ages approaches the chosen stone face");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 39, "Ages lines up beside the stone");
            for (var step = 0; step < 20; step++)
                walk.Tick(westward ? DPad.Left : DPad.Right);
            var fixedObserver = episode.Motions.Any(motion => motion is { Kind: PushSceneMotionKind.Slide, Y: 255 });
            var observerStart = walk.RoomFollower!.Value.Position;
            var textAge = westward ? 296 : 266;
            if (fixedObserver)
                Check((observerStart.X >> 8, observerStart.Y >> 8, walk.RoomFollower.Value.Facing) == (24, 56, 1),
                    $"original observer waits ready to circle the boulder: {observerStart}, {walk.RoomFollower}");
            void CheckObserver(int age)
            {
                if (!fixedObserver || age > textAge)
                    return;
                var east = Math.Clamp(age - (westward ? 197 : 193), 0, 32) * 0x100;
                var south = westward ? Math.Clamp(age - 8, 0, 64) * 0x40 : 0;
                var north = westward ? Math.Clamp(age - 239, 0, 16) * 0x100 : 0;
                var face = age >= (westward ? 239 : 235) ? 0 : 1;
                Check(walk.RoomFollower is { } actor && actor.Position == new WalkingPosition(
                          (ushort)(observerStart.X + east), (ushort)(observerStart.Y + south - north)) && actor.Facing == face &&
                      (walk.PushSceneTextId == 0x0109) == (age == textAge),
                    $"original actor motion and first aftermath text on {push} age {age}: {walk.RoomFollower}, {walk.PushSceneTextId:x4}");
            }
            Check(walk.ScenePushBody?.Phase == PushBodyPhase.Sliding &&
                  walk.Audio.Effects.SequenceEqual(new byte[] { 0xb2 }) &&
                  walk.Npcs.All(npc => npc.Placement.Text != 0x010b),
                "the stone starts after real continuous input and issues its native scrape");
            for (var step = 1; step <= 64; step++)
            {
                walk.Tick(DPad.None);
                CheckObserver(step);
                if (episode.PlayerAnimation is { } animation)
                    Check(walk.ScenePushPlayerPose == animation.At(push, step, 64),
                        $"the shared room publishes the original scripted pose at update {step}");
                Check(step == 64 ? walk.Audio.Effects.SequenceEqual(new byte[] { RoomAudio.StopEffectsCommand, 0x5b })
                    : walk.Audio.Effects.Count == 0, $"original stone effect boundary on slide tick {step}");
            }
            Check(walk.ScenePushBody is { Phase: PushBodyPhase.Settled } &&
                  (walk.RoomFlags & (westward ? 0x40 : 0x80)) != 0 &&
                  walk.Collisions[westward ? 0x22 : 0x24] == 15 && walk.Collisions[0x23] == 0,
                "the original placement publishes its destination tile and room flag");
            bool heardAftermath = false;
            int? closedAt = null;
            var aftermathOrigin = default(WalkingPosition);
            for (var tick = 0; tick < 1300 && walk.RoomFollower?.Following != true; tick++)
            {
                walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                if (walk.PushSceneTextId == 0x0109 && !heardAftermath)
                {
                    heardAftermath = true;
                    aftermathOrigin = walk.RoomFollower!.Value.Position;
                }
                else if (heardAftermath && walk.PushSceneText is null)
                    closedAt ??= tick;
                if (fixedObserver && closedAt is int closed && walk.RoomFollower is { } actor)
                {
                    var age = tick - closed;
                    if (actor.Following)
                        Check(age == 65, "the native follower returns 65 updates after the farewell text closes");
                    else
                        Check(actor.Position == aftermathOrigin with
                        {
                            Y = (ushort)(aftermathOrigin.Y - Math.Clamp(age - 32, 0, 31) * 0x80),
                        }, $"original return from the stone at update {age}: {actor.Position}");
                }
                CheckObserver(tick + 65);
                if (episode.PlayerAnimation is { } animation && walk.RoomFollower?.Following != true)
                    Check(walk.ScenePushPlayerPose == animation.At(push, tick + 65, 64),
                        $"the shared room holds the finished pose and switches to rest at update {tick + 65}");
            }
            Check(heardAftermath && walk.RoomFollower is { Following: true, Facing: 2 } resumed &&
                  FollowerPose.At(resumed.Position, resumed.Facing) == FollowerPose.At(walk.Position, walk.Facing) && !walk.ControlsLocked,
                $"source aftermath dialogue hands the actor back to the shared follower: {heardAftermath} {walk.RoomFollower} Link={walk.Position} locked={walk.ControlsLocked}");

            if (westward)
                return;

            using var meadowStage = Open("ages.orcp");
            var song = RoomPresentation.Read(meadowStage, Game.Ages);
            using var meadowLightning = Open("ages.orlt");
            var cutaways = Enumerable.Range(0, song.BackdropCount).Select(index =>
            {
                using var source = Open($"ages-stage-0039-{index:x2}.orsb");
                return StageBackdrop.Read(source);
            }).ToArray();
            walk.EnableRoomPresentation(song, song.TextIds.ToDictionary(id => id,
                id => NativeTextbox.Read(Open($"ages-text-{id:x4}.ordg"), (byte)id, playSound: command =>
                {
                    if (command == (byte)GameplaySound.GetTreasure)
                        walk.Audio.Submit(command);
                })),
                SceneLightningArtwork.Read(meadowLightning, Game.Ages), cutaways);

            Reach(DPad.Up, () => walk.Room.Address.Index == 0x49, "Ages exits the stone passage on foot");
            Reach(DPad.Up, () => walk.Room.Address.Index == 0x39, "Ages crosses into the native meadow");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 98, "Ages follows the meadow approach");
            Reach(DPad.Right, () => walk.Position.X >> 8 >= 72, "Ages aligns to the meadow cast");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 56, "Ages approaches the native bird");
            Check(walk.Npcs.Count == 7 && walk.NpcCues == 0 && walk.PanoramaFrame is null,
                "Nayru's cast is admitted; the shared script is gated");
            Hear(0x3214, 1);
            Reach(DPad.Down, () => walk.Position.Y >> 8 >= 72, "Ages meadow route to the boy's row");
            Reach(DPad.Right, () => walk.Position.X >> 8 >= 91, "Ages meadow route to the boy's face");
            Hear(0x2510, 5);
            Reach(DPad.Down, () => walk.Position.Y >> 8 >= 95, "Ages approach under the monkey");
            Reach(DPad.Right, () => walk.Position.X >> 8 >= 120, "Ages monkey column");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 92, "Ages monkey conversational range");
            Hear(0x5704, 13);
            Reach(DPad.Down, () => walk.Position.Y >> 8 >= 101, "Ages clear the monkey");
            Reach(DPad.Right, () => walk.Position.X >> 8 >= 136, "Ages rabbit column");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 92, "Ages rabbit conversational range");
            Hear(0x5705, 15);
            Reach(DPad.Down, () => walk.Position.Y >> 8 >= 102, "Ages clears the rabbit");
            Reach(DPad.Left, () => walk.Position.X >> 8 <= 75, "Ages bear path");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 56, "Ages bear row");
            Reach(DPad.Right, () => walk.Position.X >> 8 >= 76, "Ages bear conversational range");

            var bear = walk.Npcs.Single(npc => npc.Placement.Text == 0x5702);
            var prior = walk.Position;
            walk.Tick(DPad.None, ItemButtons.A);
            Check(walk.ControlsLocked && walk.NpcText is null && bear.Position.Y == 0x3800,
                $"original bear moves before speaking: player {walk.Position}, text {walk.NpcTextId:x4}");
            for (var tick = 1; tick <= 110; tick++)
            {
                walk.Tick(DPad.Right);
                var expectedBearY = 0x3800 - Math.Clamp(tick - 24, 0, 31) * 0x80;
                Check(walk.ControlsLocked && walk.Position == prior && bear.Position.Y == expectedBearY &&
                      (tick == 110 ? walk.NpcTextId == 0x5703 : walk.NpcText is null),
                    $"native bear cue update {tick}: Link {walk.Position}, bear {bear.Position}, text {walk.NpcTextId:x4}");
            }
            DrainNpc(31);
            Check((walk.RoomFlags & 0x80) != 0, "the native bear publishes its moved flag");
            Reach(DPad.Down, () => walk.Position.Y >> 8 >= 98, "Ages meadow revisit approach");
            Reach(DPad.Left, () => walk.Position.X >> 8 <= 55, "Ages meadow south column");
            Reach(DPad.Down, () => walk.Room.Address.Index == 0x49, "Ages leaves the meadow after the bear cue");
            Reach(DPad.Up, () => walk.Room.Address.Index == 0x39, "Ages re-enters the actual meadow");
            Check(walk.NpcCues == 31 && walk.Npcs.Single(npc => npc.Placement.Text == 0x5702).Position.Y == 0x2800,
                $"original meadow revisits preserve cue bits and rehydrate the moved bear at y40: {walk.NpcCues:x2}");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 98, "Ages meadow return approach");
            Reach(DPad.Right, () => walk.Position.X >> 8 >= 72, "Ages meadow return cast column");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 56, "Ages returns to the native cue row");
            Reach(DPad.Right, () => walk.Position.X >> 8 >= 96, "Ages real cue bounds near Nayru");
            for (var tick = 0; tick < 240 && walk.PresentationText is null; tick++)
                walk.Tick(DPad.None);
            Check(walk.PresentationTextId == 0x5706 && walk.ControlsLocked, "the native final cue gates the illustration");
            for (var tick = 0; tick < 2000 && walk.PresentationText is not null; tick++)
                walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            var scrolls = new HashSet<int>();
            var reload = new List<int>();
            var backgroundReset = new List<int>();
            var approachAudio = new List<byte>();
            Check(walk.RoomFollower is { Following: true }, "Impa follows Link before the song");
            var songClosed = 0;
            var followerReleased = 0;
            for (var tick = 0; tick < 700; tick++)
            {
                var panoramaWasOpen = walk.PanoramaFrame is not null;
                var hadFollower = walk.RoomFollower is not null;
                walk.Tick(DPad.None);
                if (panoramaWasOpen && walk.PanoramaFrame is null)
                    songClosed = walk.Frame;
                if (hadFollower && walk.RoomFollower is null)
                    followerReleased = walk.Frame;
                approachAudio.AddRange(walk.Audio.Effects.Where(command => command != 0x55));
                if (walk.PanoramaFrame is { ShowIllustration: true, White: 0 } view)
                    scrolls.Add(view.X);
                if (walk.ReloadPresentationBackground)
                    backgroundReset.Add(reload.Count);
                if (walk.PanoramaFrame is null && walk.StageWhite > 0)
                    reload.Add((int)MathF.Round(walk.StageWhite * 31));
            }
            VerifyPanoramaReload(song, reload, backgroundReset, 17);
            Check(scrolls.SetEquals(Enumerable.Range(0, 41)),
                "the same stage host exposes all native Ages singing views without using room code");
            for (var tick = 0; tick < 140 && walk.PresentationText is null; tick++)
            {
                walk.Tick(DPad.Right);
                approachAudio.AddRange(walk.Audio.Effects.Where(command => command != 0x55));
            }
            Check(approachAudio.SequenceEqual(new byte[] { 0x53 }), "the original post-song jump sounds once before the first dialogue");
            var positions = walk.PresentationActors.ToDictionary(actor => actor.Actor.Anchor);
            Check(walk.PresentationTextId == 0x2a00 && walk.ControlsLocked &&
                  walk.Position == new WalkingPosition(0x7800, 0x3000) &&
                  (positions[StageActor.Follower].Position.X >> 8, positions[StageActor.Follower].Position.Y >> 8) == (56, 104),
                $"the shared motion host takes Link and Impa from the picture into the native dialogue: {walk.Position}.");
            Check(songClosed > 0 && followerReleased - songClosed == 15 && walk.RoomFollower is null,
                $"original follower release at post-song update 15: close={songClosed}, release={followerReleased}");
            var beforeReveal = song.Beats[0];
            var beat = song.Beats[1];
            Check(beforeReveal.Duration == 15 && beforeReveal.Sounds.Length == 0 &&
                  beat.Duration == 86 && beat.Sounds.SequenceEqual(new[] { new RoomPresentation.StageSound(33, 0x53) }),
                "the native 101-update post-song motion sounds its jump at update 48");
            using var track = new MemoryStream(808);
            using var data = new BinaryWriter(track);
            foreach (var phase in new[] { beforeReveal, beat })
            for (var age = 0; age < phase.Duration; age++)
            {
                foreach (var actor in phase.Actors.Where(actor => actor.Anchor is StageActor.Player or StageActor.Follower))
                {
                    var point = actor.At(age).Position;
                    data.Write(point.X);
                    data.Write(point.Y);
                }
            }
            Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(track.ToArray())) ==
                  "201e152bac57c20ca74cf4cefee693b60e1fd093d3141e8547d0b23ed16bc562",
                "every native Ages post-song Link and companion position matches");

            if (beat.Actors.Length != 2)
            {
                var returnCast = beat.Actors.ToDictionary(actor => actor.Anchor);
                ushort[] visible = [StageActor.Player, StageActor.Follower, 0x7818, 0x8830, 0x5838,
                    0x7850, 0x8850, 0x6848, 0x482c, 0xfffb];
                Check(returnCast.Count == 11 && visible.All(anchor => returnCast[anchor].At(12) is { Visible: true, OamOrder: < 40 }) &&
                      !returnCast[0xfffc].At(12).Visible && !returnCast[0xfffb].At(beat.Duration - 1).Visible &&
                      returnCast[0x8830].Frames.Count > 1 && returnCast[0x8830].Size == 64,
                    "the native post-song meadow draws the whole visible cast, Ralph's jumping silhouette, and the fading note");
            }

            var reactionRalph = song.Beats[2].Actors.Single(actor => actor.Anchor == 0x8830);
            if (reactionRalph.Size != StageActor.DefaultSize)
            {
                string RalphPose(int age) => Convert.ToHexStringLower(
                    SHA256.HashData(reactionRalph.Frames[reactionRalph.At(age).Index]));
                Check(reactionRalph.Size == 64 && reactionRalph.HasOamOrdering &&
                      RalphPose(0) == "79aaac553e36608936683731546ed960bd47f53077097afcff00da2088a6c49d" &&
                      RalphPose(11) == "16f2f3beb551ce2e0b6a5480bef44fd8f0603cbd1f164a759056929adbe9e1bd",
                    "Ralph's first reaction includes the complete three-OBJ native poses");
            }

            using var palettes = new MemoryStream();
            foreach (var section in song.Beats.Skip(2))
                foreach (var color in section.PaletteTrack)
                    palettes.Write(song.PaletteFrames[color]);
            Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(palettes.ToArray())) ==
                  "e970ef91814e5189acdc8aa3c84c024cb3075e8e035ae44f501e436294e1dc76",
                "every native Ages possession backdrop palette matches");

            var nextLines = new (ushort Line, int Updates)[]
            {
                (0x1d00, 107), (0x2a22, 66), (0x1d22, 73), (0x5600, 425),
                (0x5606, 122), (0x5601, 1090), (0x5602, 356), (0x2a01, 1208),
                (0x5603, 31), (0x5604, 227), (0x5605, 511), (0x5607, 323),
            };
            walk.Audio.Submit(0x08);
            var strikeUpdate = 0;
            var visibleUpdate = 0;
            var tileUpdate = 0;
            foreach (var (line, updates) in nextLines)
            {
                for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                    walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                Check(walk.PresentationText is null, "Ages story movement waits for the current text to close");
                var close = walk.Frame;
                var possession = new List<(int Age, byte Command)>();
                while (walk.Frame - close <= updates + 8 && walk.PresentationText is null)
                {
                    walk.Tick(DPad.Right);
                    var age = walk.Frame - close;
                    Check(walk.ControlsLocked, "the native Ages possession keeps the shared movement locked");
                    if (line == 0x5600)
                    {
                        var fadeAge = age - 63;
                        var expectedLevel = fadeAge is >= 0 and < 120
                            ? Math.Max(0, 7 - (fadeAge + 1) / 8) : 7;
                        var expectedMusic = fadeAge >= 120 ? 0x2f : fadeAge >= 62 ? 0 : 0x08;
                        Check(walk.Audio.MasterLevel == expectedLevel && walk.Audio.Music == expectedMusic,
                            $"original Ages possession score at {age}: level {walk.Audio.MasterLevel}, track ${walk.Audio.Music:x2}");
                    }
                    if (line == 0x5601)
                        Check(walk.Audio.Music == (age >= 208 ? 0x1d : 0x2f),
                            $"original Ages possession score change at {age}: ${walk.Audio.Music:x2}");
                    if (line is 0x5601 or 0x5602 or 0x2a01 or 0x5605)
                        possession.AddRange(walk.Audio.Effects.Select(command => (age, command)));
                    if (line == 0x5607)
                        Check(walk.Audio.Effects.SequenceEqual(age == 81 ? new byte[] { 0x95 } : []),
                            $"original Ages warp sound at age {age}: {string.Join(",", walk.Audio.Effects)}");
                    if (line != 0x5605)
                        continue;
                    var strike = walk.SceneLightning.SingleOrDefault();
                    if (strike is { Origin: { X: 40, Y: 36 } })
                    {
                        if (strikeUpdate == 0)
                            strikeUpdate = age;
                        if (visibleUpdate == 0 && strike.Frame is not null)
                            visibleUpdate = age;
                    }
                    if (tileUpdate == 0 && walk.ChangedTiles.GetValueOrDefault(0x22) == 0xd7)
                        tileUpdate = age;
                }
                (int Age, byte Command)[] expectedEffects = line switch
                {
                    0x5601 => [(87, 0x67), (360, 0x75), (361, 0x75), (385, 0x75), (396, 0x75),
                        (481, 0x6b), (525, 0x6b), (609, 0x6b), (657, 0x6b), (717, 0x6b), (751, 0x6b),
                        (817, 0x8d), (938, 0xab)],
                    0x5602 => [(93, 0x8d)],
                    0x2a01 => [.. Enumerable.Range(0, 14).Select(i => (42 + i * 16, (byte)0xb8)),
                        (256, 0x6b), (294, 0x73), (883, 0xab), (1147, 0x74)],
                    0x5605 => [(64, 0xd2), (73, 0x73), (77, 0x73), (235, 0x6b), (342, 0x6a)],
                    _ => [],
                };
                Check(possession.SequenceEqual(expectedEffects),
                    $"original Ages stage effects before {line:x4}: {string.Join(",", possession)}");
                Check(walk.PresentationTextId == line && walk.Frame - close == updates,
                    $"native Ages line {line:x4} opens after {updates} updates: {walk.PresentationTextId:x4}/{walk.Frame - close}");
                if (line == 0x1d00)
                {
                    string[] expected =
                    [
                        "79aaac553e36608936683731546ed960bd47f53077097afcff00da2088a6c49d",
                        "4b0615879ccb27ded9bf783da164172828b7dae202dd69ff5f66ead89c7d5315",
                        "16f2f3beb551ce2e0b6a5480bef44fd8f0603cbd1f164a759056929adbe9e1bd",
                    ];
                    for (var age = 0; age < 8; age++)
                    {
                        var ralph = walk.PresentationActors.Single(pose => pose.Actor.Anchor == 0x8830);
                        var digest = ralph.Visible ? Convert.ToHexStringLower(SHA256.HashData(ralph.Actor.Frames[ralph.Index])) : "hidden";
                        Check(walk.PresentationTextId == line && ralph.OamOrder == 16 && digest == expected[Math.Min(age, 2)],
                            $"Ralph turns and holds the original facing during his reply at update {age}: OBJ {ralph.OamOrder}, {digest}");
                        walk.Tick(DPad.None);
                    }
                }
            }
            Check(strikeUpdate == 62 && visibleUpdate == 64 && tileUpdate == 66 && walk.PresentationEffectCues == 0xff,
                $"original Ages lightning and room effect: launched {strikeUpdate}, visible {visibleUpdate}, tile {tileUpdate}");
            Check(!walk.PresentationActors.Single(pose => pose.Actor.Anchor == 0x7818).Visible,
                "the original Nayru actor is gone before the aftermath dialogue");



            for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.PresentationText is null && cutaways.Length == 16, "Ages aftermath gates the four cutaways and their native conclusion");
            var cutawayFrames = new int[4];
            var cutawayUpdates = cutaways.Take(4).Sum(cut => cut.Duration);
            var activePlanes = new HashSet<ushort>();
            for (var age = 0; age < cutawayUpdates; age++)
            {
                walk.Tick(DPad.Right);
                var shot = walk.StageBackdropFrame;
                var index = shot is { } stage ? Array.IndexOf(cutaways, stage.Artwork) : -1;
                Check(walk.ControlsLocked && index >= 0 && shot!.Value.Cue == cutaways[index].At(cutawayFrames[index]++),
                    "Ages advances the same stage interpreter's native camera and tile plane");
                if (index == 1)
                    activePlanes.Add(shot!.Value.Cue.Plane);
            }
            Check(activePlanes.Count > 1 && cutawayFrames.SequenceEqual([121, 1041, 654, 706]),
                $"Ages visits each imported cutaway with animated tile planes: {string.Join(",", cutawayFrames)}");

            var finale = new (ushort Line, int Updates)[]
            {
                (0x2a02, 151), (0x2a03, 284), (0x2a04, 330), (0x2a05, 182), (0x2a06, 180),
                (0x0110, 529), (0x0112, 62), (0x0115, 32), (0x001c, 34), (0x0117, 62),
            };
            var finish = walk.Frame;
            using var meadowAnimationBytes = Open("ages-tile-animation-00.ortn");
            var meadowAnimation = RoomTileAnimation.Read(meadowAnimationBytes, Game.Ages, 0);
            var meadowClock = new RoomTileAnimationClock();
            meadowClock.Start(meadowAnimation, fromOpening: true);
            using var meadowFlowerFrames = new MemoryStream();
            var meadowReloads = new List<int>();
            var meadowPatterns = new byte[8192];
            foreach (var (line, updates) in finale)
            {
                for (var age = 0; age < updates; age++)
                {
                    walk.Tick(DPad.Right);
                    Check(!walk.HasStoryFlag(0x0a) && walk.ControlsLocked, "Ages menus stay locked before native intro completion");
                    if (line == 0x2a02)
                    {
                        if (walk.ReloadPresentationBackground)
                        {
                            meadowReloads.Add(age);
                            meadowClock.Start(meadowAnimation);
                        }
                        else
                            meadowClock.Tick(meadowAnimation, scrolling: false);
                        if (meadowReloads.Count == 1 && meadowFlowerFrames.Length < 70 * 32)
                        {
                            meadowClock.Current!.Overlay(meadowPatterns);
                            // The two visible meadow flower patterns live in signed bank 1 tiles $8a/$8b.
                            meadowFlowerFrames.Write(meadowPatterns.AsSpan(266 * 16, 32));
                        }
                    }
                    if (line == 0x2a06)
                        Check(walk.Audio.Effects.Contains((byte)0x78) == (age == 58),
                            "Ages finale keeps the native boomerang cue at update 59");
                }
                Check(walk.PresentationTextId == line && walk.Frame - finish == updates &&
                      walk.Room.Address == new LayoutAddress(0, 0x39),
                    $"Ages finale line {line:x4} opens after {updates} updates, got {walk.PresentationTextId:x4}");
                if (line == 0x2a02)
                    Check(walk.Audio.Music == 0x1f, "Nayru's finale starts the original Sadness score");
                if (line == 0x0117)
                    Check(walk.StageUsesLiveStatusBar, "Ages keeps the equipped sword in the HUD after the award text closes");
                if (line == 0x0110)
                    Check(walk.Audio.Music == 0 && walk.Audio.MasterLevel == 0,
                        "the native medium fade has finished before Impa speaks");
                if (line is 0x0115 or 0x001c)
                    Check(walk.Inventory.B == (line == 0x001c ? InventoryItem.Sword : InventoryItem.None),
                        "Impa grants the level-one sword on the original item text, not before");
                var fanfare = new List<int>();
                var opened = walk.Frame;
                var fieldBackdrop = walk.StageBackdropFrame;
                var fieldTop = line is >= 0x2a02 and <= 0x2a06 ? 80 : 8;
                RecordFanfare();
                if (line == 0x001c)
                    VerifyFieldTextbox(walk, cutaways[^1], 0, Game.Ages);
                else
                    VerifyHeldFieldTextbox(walk, 0, fieldTop, fieldBackdrop);
                if (line == 0x2a02)
                    VerifyPortalPose(0);
                for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                {
                    walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                    if (line == 0x001c)
                    {
                        RecordFanfare();
                        if (walk.Frame - opened is <= 8 or 60)
                            VerifyFieldTextbox(walk, cutaways[^1], walk.Frame - opened, Game.Ages);
                    }
                    else if (walk.Frame - opened is 1 or 2)
                        VerifyHeldFieldTextbox(walk, walk.Frame - opened, fieldTop, fieldBackdrop);
                    if (line == 0x2a02 && walk.Frame - opened is <= 14 or 60 or 106 or 107 or 108)
                        VerifyPortalPose(walk.Frame - opened);
                }
                Check(fanfare.SequenceEqual(line == 0x001c ? [0, 2] : []),
                    $"Ages native sword fanfare at textbox ages 0 and 2, actual {string.Join(",", fanfare)}");

                void VerifyPortalPose(int age)
                {
                    var portal = walk.PresentationActors.Single(pose => pose.Actor.Anchor == 0xffe1);
                    var visible = age >= 2 && age % 2 == 0;
                    Check(portal.Position == new WalkingPosition(0x2800, 0x2800) &&
                          portal.Visible == visible &&
                          (!visible || portal.Index == (age / 2 - 1) % 3 && portal.OamOrder == 11),
                        $"the native time portal flickers and rotates under Ages dialogue at update {age}: {portal}");
                }

                void RecordFanfare()
                {
                    foreach (var command in walk.Audio.Effects)
                        if (command == (byte)GameplaySound.GetTreasure)
                            fanfare.Add(walk.Frame - opened);
                }
                finish = walk.Frame;
            }
            Check(meadowReloads.SequenceEqual([29]) &&
                  Convert.ToHexStringLower(SHA256.HashData(meadowFlowerFrames.ToArray())) ==
                  "8e0da66a829d8bc59abedbfae9c3006b7c0c4546b1b5f8236d80e57d6229a8d9",
                $"Ages reloads the field clock once and publishes 70 original flower frames: {string.Join(",", meadowReloads)}");
            for (var age = 1; age <= 201 && !walk.HasStoryFlag(0x0a); age++)
            {
                walk.Tick(DPad.Right);
                Check(walk.Audio.Music == (age < 170 ? 0 : 3),
                    $"Ages starts the overworld score on original post-text update 170, found {walk.Audio.Music:x2} at {age}");
            }
            Check(walk.Frame - finish == 201 && walk.HasStoryFlag(0x0a) &&
                  walk.Room.Address == new LayoutAddress(0, 0x39) && (walk.Position.X >> 8, walk.Position.Y >> 8, walk.Facing) == (73, 103, 3) &&
                  walk.Inventory.B == InventoryItem.Sword && walk.Inventory.Level(InventoryItem.Sword) == 1 &&
                  walk.RoomFlags == 0xf8 && walk.Npcs.Count == 0 && walk.RoomFollower is null,
                "Ages unlocks menus with its actual landing and sword, after retiring the opening cast");
            walk.Tick(DPad.None);
            Check(!walk.ControlsLocked, "Ages hands input back to the admitted room");
            var saved = GameplayProgress.Decode(walk.CaptureProgress().Encode(), Game.Ages);
            Check(saved.Landing == new PrologueLanding(new(0, 0x8a), new(0x4800, 0x3800), 0, 0),
                "Ages uses the native post-intro reload entrance");
            var resumedSession = Build(Game.Ages, [0x8a], saved.Landing.Position);
            resumedSession.EnableGroundEffects(initialFacing: saved.Landing.Facing);
            resumedSession.RestoreProgress(saved);
            resumedSession.Tick(DPad.None);
            Check(resumedSession.Room.Address == saved.Landing.Room && resumedSession.Inventory.B == InventoryItem.Sword &&
                  resumedSession.HasStoryFlag(0x0a) && resumedSession.RoomFlagsAt(new(0, 0x39)) == 0xf8,
                "Ages restores inventory, completed story and meadow changes into the real reload room");

            using (var loadRuleBytes = Open("ages.orlr"))
            using (var world = Open("ages.orly"))
            {
                var rules = RoomLoadRules.Read(loadRuleBytes, Game.Ages);
                var room = walk.Room.Address;
                var native = LayoutPack.Read(world, Game.Ages).Get(room);
                var restored = rules.Apply(native, rules.ActiveMask(room, walk.RoomFlagsAt, walk.HasStoryFlag));
                Check(native.TileAt(2, 2) != 0xd7 && restored.TileAt(2, 2) == 0xd7,
                    "the room loader restores the original lightning tile on later visits");
            }


            void Hear(ushort text, byte cues)
            {
                walk.Tick(DPad.None, ItemButtons.A);
                Check(walk.NpcTextId == text, $"Ages on-foot talk {text:x4}, {walk.Position} facing {walk.Facing}, read {walk.NpcTextId:x4}");
                DrainNpc(cues);
            }

            void DrainNpc(byte cues)
            {
                for (var tick = 0; tick < 2000 && walk.NpcText is not null; tick++)
                    walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.None : ItemButtons.A);
                walk.Tick(DPad.None);
                Check(walk.NpcText is null && walk.NpcCues == cues, $"Ages conversation completes on cue {cues:x2}");
            }



        }

        void VerifyCast()
        {
            using var reader = Open("seasons.orns");
            var cast = RoomNpcSpawnCatalog.Read(reader, Game.Seasons);
            var room = new LayoutAddress(0, 0x98);
            var castInCamp = cast.In(room, 0).ToArray();
            var afterCamp = new LayoutAddress(0, 0xb6);
            Check(!cast.In(afterCamp, 0).Any() &&
                  cast.In(afterCamp, 0x40).Single() is { Text: 0x2503, X: 24, Y: 40 },
                "post-intro Impa is sustained only by the original room flag");
            Check(castInCamp.Select(placement => placement.Text).SequenceEqual(
                new ushort[] { 0xc00, 0xc01, 0xc02, 0xc03, 0xc04, 0, 0xc06 }) &&
                  !cast.In(room, 0x40).Any(), "Seasons native cast and removal flag");
            VerifySprite("seasons", castInCamp.Single(actor => actor.Text == 0x0c06), false,
                "11fc6e31d368128206fb6a59434dcdad64bc029e2247451383f1a12332c6976d",
                "bb042ad0ecab581abb14de55cb71aeeb4f2c8c027d360ca8772a8a3175ce94af");
            using var patchStream = Open("seasons-room-vram-0098-0.orvp");
            var patch = RoomVramPatch.Read(patchStream, Game.Seasons, room, 0);
            Check(patch.IsActive(0, _ => false) && !patch.IsActive(0x40, _ => false), "camp graphics use the same condition");
            var walk = Build(Game.Seasons, [0x97, 0x98, 0xb6], new(0x4800, 0x4800), patch);
            using var presentationBytes = Open("seasons.orcp");
            using var lightningBytes = Open("seasons.orlt");
            var presentation = RoomPresentation.Read(presentationBytes, Game.Seasons);
            var lightning = SceneLightningArtwork.Read(lightningBytes, Game.Seasons);
            Check(presentation.PaletteFrames.Length == 33 &&
                  Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                      presentation.PaletteFrames.SelectMany(frame => frame).ToArray())) ==
                  "21fce21336a05498fe89c0859a1d64f8151b85b7ec714f4fa32ba14ec79d866a",
                "all native CGB storm palette frames match");
            var normalPatch = new byte[160 * 128 * 3];
            var indexedPatch = new byte[normalPatch.Length];
            patch.ApplyRgb(normalPatch, 160, 128);
            patch.ApplyRgb(indexedPatch, 160, 128, palette: presentation.PaletteFrames[0]);
            Check(normalPatch.Zip(indexedPatch).All(pair => (pair.First & 248) == pair.Second),
                "indexed camp overlay reconstructs the source room colors");
            patch.ApplyRgb(indexedPatch, 160, 128, palette: presentation.PaletteFrames[^1]);
            Check(normalPatch.Zip(indexedPatch).Any(pair => (pair.First & 248) != pair.Second),
                "the scene palette also changes the indexed camp overlay");
            var pixels = new byte[presentation.Width * StartupClip.Height * 3];
            presentation.CopyRgb(pixels);
            Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pixels)) ==
                "774453ff8a4c918778d89f038cf63a496001fa105a3d5ee4c1888f25db723696",
                "Seasons wide illustration uses the original PPU pixels");
            var backdrops = Enumerable.Range(0, presentation.BackdropCount).Select(index =>
            {
                using var source = Open($"seasons-stage-0098-{index:x2}.orsb");
                return StageBackdrop.Read(source);
            }).ToArray();
            Check(backdrops.Length == 11, "the native castle and exterior backdrops are admitted");
            const string exteriorTiming = "d09ed5b2e3eebdd6bda85a64ec3186db54f04a96238dfb27c616defce445048b";
            const string interiorTiming = "8bb6eb24b5cf04f8abc9ea4067259614413cb465a033284e8b0609eb996ba1c8";
            VerifyBackdrop(backdrops[0], 417, exteriorTiming,
                "4fc5655bb3545d2d5a309c501a4d69828e6d093b04ce630d80c95bcc66053928");
            VerifyBackdrop(backdrops[1], 195, interiorTiming,
                "3bb414c19d9c9396a6c1da654ecb1bf769caf18ade52289aaad6244c60c737d6");
            VerifyBackdrop(backdrops[2], 523,
                "fa64ee7dac6852e1df351aa431ed300684a1c7996bc34e6dfefb8c80515f3067",
                "4fc5655bb3545d2d5a309c501a4d69828e6d093b04ce630d80c95bcc66053928");
            VerifyBackdrop(backdrops[3], 312, "d0b35ffd36f100e8163badc84546834c9390f6ca43659f1b07216274e7982fd0",
                "c45f6c1b78242eeac8ef00136961182ceb0ab8149be28258d8a25e541f90c371", animated: true);
            VerifyBackdrop(backdrops[4], 61, "a687af74484549f17015c00983203a04b00ac86ac3fa8fb32491905f82e0d315",
                "9c7b873f76b27b3d06e95a59f2f56438d80e6560063032ee0abafe7775c451f8", animated: true);
            walk.EnableRoomPresentation(presentation, presentation.TextIds.ToDictionary(id => id,
                id => NativeTextbox.Read(Open($"seasons-text-{id:x4}.ordg"), (byte)id)), lightning, backdrops);

            static void VerifyBackdrop(StageBackdrop art, int duration, string timing, string image, bool animated = false)
            {
                Check(art.Duration == duration, $"original staged background has {duration} updates");
                using var trace = new MemoryStream(art.Duration * 66);
                for (var age = 0; age < art.Duration; age++)
                {
                    var cue = art.At(age);
                    trace.WriteByte(cue.ScrollX);
                    trace.WriteByte(cue.ScrollY);
                    trace.Write(art.PaletteAt(cue.Palette));
                }
                Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(trace.ToArray())) == timing,
                    "every original background scroll and palette are reproduced");
                var pixels = new byte[art.Width * art.Height * 3];
                using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                for (var age = animated ? 0 : art.Duration - 1; age < art.Duration; age++)
                {
                    art.CopyRgb(art.At(age), pixels);
                    hash.AppendData(pixels);
                }
                Check(Convert.ToHexStringLower(hash.GetHashAndReset()) == image,
                    "the source stage tiles and palettes reconstruct the original CGB colors");
            }
            var first = castInCamp[0];
            using var fontBytes = Open("seasons.ornf");
            var font = DialogueFont.Read(fontBytes, Game.Seasons);
            walk.EnableNpcs(ground => cast.In(ground.Address, walk.RoomFlagsAt(ground.Address)).Select(placement =>
            {
                var key = $"seasons-npc-{placement.ArtworkKey}";
                NpcIdleArtwork.Read(Open(key + ".orna"), placement);
                NativeTextbox? text = placement.Text switch
                {
                    0 => null,
                    0x0c04 or 0x0c06 => NativeTextbox.Read(Open($"seasons-text-{placement.Text:x4}-name-3.ordg"), (byte)placement.Text, font, "Tim"),
                    _ => NativeTextbox.Read(Open(key + ".ordg"), (byte)placement.Text),
                };
                return new NpcDialogue(placement, text, ReadTalk(placement.RepeatText),
                    ReadTalk(placement.CueDialogue?.Text ?? 0));
                NativeTextbox? ReadTalk(ushort id) => id == 0 ? null :
                    NativeTextbox.Read(Open($"seasons-text-{id:x4}.ordg"), (byte)id);
            }), retainCues: cast.RetainsCues);
            for (var i = 0; i < 180 && (walk.Room.Address != room || walk.Position.X < 0x1700); i++)
                walk.Tick(DPad.Right);
            Check(walk.Room.Address == room && walk.Npcs.Count == 7, "Seasons real east scroll admits the camp actors");
            for (var i = 0; i < 23; i++)
                walk.Tick(DPad.Up);
            Check(first.CanTalkFrom(walk.Position, (byte)walk.Facing), $"Seasons approach is in native A-button range: x={walk.Position.X:x4} y={walk.Position.Y:x4} facing={walk.Facing}");
            Talk(0x0c00, 0x00, 0x01);
            Move(DPad.Down, 72);
            Scroll(DPad.Left, new(0, 0x97));
            for (var update = 0; update < 10; update++)
                walk.Tick(DPad.None);
            Scroll(DPad.Right, room);
            Check(walk.NpcCues == 0x01, "Seasons retains original camp conversation cues after the wagon detour");
            Move(DPad.Right, 56);
            Move(DPad.Down, 91);
            Talk(0x0c04, 0x01, 0x11);
            Talk(0x0c05, 0x11, 0x11);
            Move(DPad.Up, 48);
            Move(DPad.Right, 72);
            Move(DPad.Up, 42);
            Talk(0x0c06, 0x11, 0x31);
            Talk(0x0c06, 0x31, 0x31);
            Move(DPad.Down, 49);
            Move(DPad.Right, 116);
            Move(DPad.Down, 58);
            Talk(0x0c02, 0x31, 0x35);
            Move(DPad.Left, 100);
            Move(DPad.Down, 89);
            Move(DPad.Right, 104);
            Talk(0x0c03, 0x35, 0x3d);
            Move(DPad.Left, 96);
            Talk(0x0c01, 0x3d, 0x3f);
            Move(DPad.Up, 48);
            Move(DPad.Left, 72);
            Move(DPad.Up, 42);
            Talk(0x0c07, 0x3f, 0x7f);
            var kickoff = walk.Frame;
            var lockedAt = walk.Position;
            int? actorEntrance = null;
            var reload = new List<int>();
            var backgroundReset = new List<int>();
            while (walk.Frame - kickoff < 950 && walk.PresentationText is null)
            {
                walk.Tick(DPad.Right);
                var elapsed = walk.Frame - kickoff;
                if (walk.PresentationActors.Any())
                    actorEntrance ??= elapsed;
                if (walk.ReloadPresentationBackground)
                    backgroundReset.Add(reload.Count);
                if (walk.PanoramaFrame is null && walk.StageWhite > 0)
                    reload.Add((int)MathF.Round(walk.StageWhite * 31));
                Check(walk.ControlsLocked, "the native sequence never gives early movement control");
                if (elapsed < 659)
                    Check(walk.Position == lockedAt, "Link remains at the conversation approach until the native scene handoff");
                if (elapsed == 34)
                    Check(walk.PanoramaFrame is { ShowIllustration: true, X: 0, White: 0 }, "native first clear image");
                if (elapsed == 347)
                    Check(walk.PanoramaFrame is { X: 40, White: 0 }, "native pan ends after 40 pixels");
            }
            VerifyPanoramaReload(presentation, reload, backgroundReset, 14);
            if (presentation.Beats[0].Actors.Length != 2)
            {
                var dance = presentation.Beats.Take(3).ToArray();
                Check(dance.Sum(beat => beat.Duration) == 240 &&
                      dance.All(beat => beat.Actors.Length == 8 &&
                          beat.Actors.All(actor => actor.HasMotion && actor.HasOamOrdering)),
                    "the native dance draws Link and all seven camp actors through the first dialogue");
            }
            Check(actorEntrance == 659 && walk.Frame - kickoff == 899 &&
                  walk.PresentationTextId == 0x0c17 && walk.Position == new WalkingPosition(0x5000, 0x3000) &&
                  walk.PresentationActors.Any(pose => pose.Actor.Anchor == 0x4810 && pose.Actor.X == 96 && pose.Actor.Y == 48),
                $"the native scene positions Link and Din, then opens their dialogue: {actorEntrance}/{walk.Frame - kickoff}");
            DrainCampFieldText();
            Check(walk.PresentationText is null, "dance textbox closes at the original gates");

            void DrainCampFieldText()
            {
                var line = walk.PresentationTextId;
                VerifyHeldFieldTextbox(walk, 0, 80, null);
                VerifyWindPose(0);
                for (var i = 0; i < 2000 && walk.PresentationText is not null; i++)
                {
                    walk.Tick(DPad.Right, i % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                    if (i < 2)
                        VerifyHeldFieldTextbox(walk, i + 1, 80, null);
                    if (i < 21 && walk.PresentationText is not null)
                        VerifyWindPose(i + 1);
                }

                void VerifyWindPose(int age)
                {
                    if (line is not (0x0c09 or 0x0c14))
                        return;
                    var turn = line == 0x0c09 ? 7 : 3;
                    var wind = walk.PresentationActors.Single(pose => pose.Actor.Anchor == 0xfffe);
                    var pose = age >= turn && (age - turn) % 12 < 6 ? 1 : 0;
                    Check(wind.Visible && wind.Index == pose && wind.OamOrder == 4,
                        $"the native Seasons tornado rotates under {line:x4} at update {age}: {wind}");
                }
            }
            var afterText = walk.Frame;
            walk.Audio.Submit(0x08);
            var stormSounds = new List<(int Age, byte Command)>();
            var strikeStarts = new List<(int Age, byte X, byte Y)>();
            var visibleStrikes = new List<int>();
            var seenStrikes = new HashSet<SceneLightningStrike>();
            var seenVisible = new HashSet<SceneLightningStrike>();
            while (walk.Frame - afterText < 700 && walk.PresentationText is null)
            {
                walk.Tick(DPad.Right);
                Check(walk.ControlsLocked && walk.Position == new WalkingPosition(0x5000, 0x3000), "the storm remains scripted");
                var elapsed = walk.Frame - afterText;
                if (presentation.Beats[3].Actors.Length != 2 && elapsed is 1 or 59 or 60 or 150 or 209 or 210)
                {
                    var poses = walk.PresentationActors.ToDictionary(actor => actor.Actor.Anchor);
                    Check(presentation.Beats[3].Duration == 210 && poses.Count == 8 &&
                          poses[0x5845].Visible == (elapsed < 210) && poses[StageActor.Player].Visible,
                        $"the full native troupe continues after dialogue, then the juggler leaves at update 210: {elapsed}");
                }
                stormSounds.AddRange(walk.Audio.Effects.Select(command => (elapsed - 211, command)));
                Check(walk.Audio.Music == (elapsed < 211 ? 0x08 : 0),
                    $"original Seasons score stops with the first lightning at update 211, got ${walk.Audio.Music:x2} at {elapsed}");
                if (elapsed is >= 211 and <= 243)
                    Check(walk.StagePaletteFrame == elapsed - 211 &&
                          walk.ActiveStagePalette.SequenceEqual(presentation.PaletteFrames[elapsed - 211]),
                        $"native BG publication during storm fade at {elapsed}");
                foreach (var strike in walk.SceneLightning)
                {
                    if (seenStrikes.Add(strike))
                        strikeStarts.Add((elapsed, strike.Origin.X, strike.Origin.Y));
                    if (strike.Frame is not null && seenVisible.Add(strike))
                        visibleStrikes.Add(elapsed);
                }
            }
            Check(strikeStarts.SequenceEqual(new (int, byte, byte)[]
            {
                (211,32,80), (303,88,112), (363,128,64), (403,48,24), (443,128,16),
                (473,72,64), (503,112,32), (523,136,120), (543,112,112), (563,64,64),
            }), $"original lightning launch sequence: {string.Join(",", strikeStarts)}");
            var nativeStormSounds = new List<(int Age, byte Command)> { (2, 0x98), (3, 0xd2), (11, 0x73), (15, 0x73) };
            foreach (var age in new[] { 92, 152, 192, 232, 262, 292, 312, 332, 352 })
                nativeStormSounds.AddRange([(age + 1, (byte)0xd2), (age + 9, (byte)0x73), (age + 13, (byte)0x73)]);
            Check(stormSounds.SequenceEqual(nativeStormSounds), $"original storm sound sequence: {string.Join(",", stormSounds)}");
            Check(visibleStrikes.SequenceEqual(strikeStarts.Select((strike, index) => strike.Age + (index == 0 ? 3 : 1))),
                "actual visible integrated phases match both native start orders");
            Check(walk.PresentationTextId == 0x0c08 && walk.Frame - afterText == 643 && walk.PresentationEffectCues == 15,
                $"original storm text and all four cues: {walk.PresentationTextId:x4}/{walk.Frame - afterText}/{walk.PresentationEffectCues}");
            var heldActors = walk.PresentationActors.ToDictionary(actor => actor.Actor.Anchor);
            Check(heldActors.Count == 8 && heldActors.TryGetValue(StageActor.Player, out var linkHeld) &&
                  heldActors.TryGetValue(0x4810, out var dinHeld) &&
                  PoseDigest(linkHeld) == "06FF836A8E31A0567B78CB923AE4CF18BA273C81CD09E362A8913FBF67C6FADD" &&
                  PoseDigest(dinHeld) == "CFBEC3E17D1869149F81C835FBADA9D4E12CF28EBE951F791640B1C0DFFA771A" &&
                  heldActors.TryGetValue(0x5845, out var removedJuggler) && !removedJuggler.Visible &&
                  heldActors.Values.Where(pose => pose.Visible).Select(pose => pose.OamOrder).Order().SequenceEqual(
                      new byte[] { 4, 7, 11, 14, 16, 18, 21 }),
                "the thunder dialogue draws the original held troupe poses in OAM order without the departed juggler");

            static string PoseDigest(RoomActorPose pose)
                => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pose.Actor.Frames[pose.Index]));

            foreach (var cell in new[] { 0x65, 0x75, 0x07, 0x08, 0x18, 0x78, 0x66, 0x67, 0x76, 0x77 })
                Check(walk.ChangedTiles.ContainsKey(cell) && walk.Collisions[cell] == 0, $"original restored storm cell {cell:x2}");

            var scatter = new (int Age, byte Command)[] { (1, 0xd2), (10, 0x73), (14, 0x73), (54, 0xd3),
                (118, 0xd3), (182, 0xd3), (246, 0xd3), (310, 0xd3), (374, 0xd3), (438, 0xd3), (502, 0xd3), (566, 0xd3) };
            void AdvanceTheScene(ushort line, int expectedDelay, WalkingPosition player, WalkingPosition tornado, bool dinVisible)
            {
                DrainCampFieldText();
                Check(walk.PresentationText is null, "native text closes before the next scene motion");
                var start = walk.Frame;
                var sounds = new List<(int Age, byte Command)>();
                while (walk.Frame - start <= expectedDelay + 8 && walk.PresentationText is null)
                {
                    walk.Tick(DPad.Right);
                    Check(walk.ControlsLocked, "the native staged movement cannot be interrupted");
                    var age = walk.Frame - start - 1;
                    sounds.AddRange(walk.Audio.Effects.Select(command => (age, command)));
                    if (line == 0x0c09)
                        Check(walk.Audio.Music == (age < 7 ? 0 : 0x21),
                            $"original Seasons tornado score at {age}: ${walk.Audio.Music:x2}");
                }
                Check(sounds.SequenceEqual(line == 0x0c09 ? scatter : new (int, byte)[] { (31, 0xd3), (95, 0xd3) }),
                    $"native camp scene sound timing before {line:x4}: {string.Join(",", sounds)}");

                var actors = walk.PresentationActors.ToDictionary(actor => actor.Actor.Anchor);
                var playerPose = actors[StageActor.Player];
                var whirlwind = actors[0xfffe];
                static (int X, int Y) Pixels(WalkingPosition position) => (position.X >> 8, position.Y >> 8);
                Check(walk.PresentationTextId == line && walk.Frame - start == expectedDelay &&
                      Pixels(walk.Position) == Pixels(player) && playerPose.Position == walk.Position &&
                      whirlwind.Visible && Pixels(whirlwind.Position) == Pixels(tornado) &&
                      actors[0x4810].Visible == dinVisible,
                    $"native stage {line:x4}: delay={walk.Frame - start}; Link {Pixels(walk.Position)}; tornado {Pixels(whirlwind.Position)}; Din visible={actors[0x4810].Visible}");
            }

            AdvanceTheScene(0x0c09, 630, new(0x3f00, 0x3000), new(0x1600, 0x3800), true);
            AdvanceTheScene(0x0c14, 135, new(0x5300, 0x5e00), new(0x6600, 0x3800), false);

            DrainCampFieldText();
            Check(walk.PresentationText is null, "Din's last camp dialogue gates the castle cut");
            var departure = walk.Frame;
            var departureAudio = new List<(int Age, byte Command)>();
            var castleAudio = new List<(int Age, byte Command)>();
            var backdropUpdates = new int[backdrops.Length];
            while (walk.Frame - departure < 1020 && walk.PresentationText is null)
            {
                walk.Tick(DPad.Right);
                Check(walk.ControlsLocked, "the native change of stage does not restore gameplay");
                var age = walk.Frame - departure - 1;
                if (age < presentation.Beats[7].Duration)
                    departureAudio.AddRange(walk.Audio.Effects.Select(command => (age, command)));
                if (walk.StageBackdropFrame is not { } shown || walk.PresentationText is not null)
                    continue;
                var index = Array.IndexOf(backdrops, shown.Artwork);
                var castleAge = backdropUpdates[0] + backdropUpdates[1];
                castleAudio.AddRange(walk.Audio.Effects.Select(command => (castleAge, command)));
                Check(walk.Audio.Music == (castleAge < 8 ? 0x21 : 0x1c),
                    $"original Onox score at {castleAge}: ${walk.Audio.Music:x2}");
                Check(index >= 0 && shown.Cue == shown.Artwork.At(backdropUpdates[index]++),
                    "the stage interpreter advances source camera and palette at every update");
            }
            Check(departureAudio.SequenceEqual(new (int, byte)[] { (30, 0x53), (48, 0xd3),
                (112, 0xd3), (176, 0xd3), (240, 0xd3) }),
                $"native camp scene sound timing before the castle: {string.Join(",", departureAudio)}");
            Check(castleAudio.SequenceEqual(new (int, byte)[] { (104, 0xd2), (112, 0xd2), (236, 0xd2),
                (242, 0xd2), (248, 0xd2), (254, 0xd2), (461, 0x70), (482, 0x70), (504, 0x70),
                (526, 0x70), (548, 0x70) }), $"native castle effects: {string.Join(",", castleAudio)}");
            var inside = walk.PresentationActors.ToDictionary(actor => actor.Actor.Anchor);
            Check(walk.PresentationTextId == 0x1e00 && !walk.PresentationTextUsesField && walk.PresentationTextVisible &&
                  backdropUpdates.SequenceEqual(new[] { 417, 195, 0, 0, 0, 0, 0, 0, 0, 0, 0 }) &&
                  walk.Frame - departure == 998 && walk.StageBackdropFrame is { Cue: { ScrollX: 48, ScrollY: 16 } } &&
                  inside[0xff00] is { Visible: true, Position.Y: 0x5300 } &&
                  inside[0xff01] is { Visible: true, Position.Y: 0x8900 },
                $"the original Onox line opens after the exterior and interior: {walk.PresentationTextId:x4} " +
                $"at {walk.Frame - departure}; updates={string.Join(",", backdropUpdates)}");

            foreach (var next in new ushort[] { 0x1e02, 0x1e03, 0x1e04 })
            {
                for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                    walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                Check(walk.PresentationText is null, "the native castle dialogue waits for text to close");
                var closed = walk.Frame;
                while (walk.Frame - closed < 16 && walk.PresentationText is null)
                    walk.Tick(DPad.Right);
                Check(walk.PresentationTextId == next && walk.Frame - closed == 11 && walk.ControlsLocked &&
                      walk.StageBackdropFrame is { Cue: { ScrollX: 48, ScrollY: 16 } },
                    $"castle dialogue {next:x4} opens on its native post-text update: {walk.Frame - closed}");
            }

            for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.PresentationText is null, "the native four-gem sequence waits for Onox's line to close");
            var gather = walk.Frame;
            var gemUpdate = 0;
            while (walk.Frame - gather < 535 && walk.PresentationText is null)
            {
                walk.Tick(DPad.Right);
                Check(walk.ControlsLocked, "the native gem scene keeps controls locked");
                if (walk.StageBackdropFrame is { } field && ReferenceEquals(field.Artwork, backdrops[2]) &&
                    walk.PresentationText is null)
                    Check(field.Cue == backdrops[2].At(gemUpdate++), "the native gem backdrop restores every palette and camera update");
            }
            var gems = walk.PresentationActors.Where(actor => actor.Actor.Anchor is >= 0xff02 and <= 0xff05)
                .Select(actor => (X: actor.Position.X >> 8, Y: actor.Position.Y >> 8, actor.Visible)).ToArray();
            Check(gemUpdate == 523 && walk.Frame - gather == 524 && walk.PresentationTextId == 0x1e05 &&
                  gems.Length == 4 && gems.All(gem => gem.Visible) &&
                  gems.Select(gem => (gem.X, gem.Y)).ToHashSet().SetEquals([(131, 75), (125, 75), (131, 69), (125, 69)]),
                $"the original four gems converge before 1e05: {walk.Frame - gather} updates, actors {string.Join(",", gems)}");



            for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.PresentationText is null, "native gem dialogue gates the crystal reveal");
            var reveal = walk.Frame;
            Array.Clear(backdropUpdates);
            var heldCrystal = false;
            while (walk.Frame - reveal < 390 && walk.PresentationText is null)
            {
                walk.Tick(DPad.Right);
                Check(walk.ControlsLocked, "the crystal reveal keeps controls locked");
                if (walk.StageBackdropFrame is not { } field || walk.PresentationText is not null)
                    continue;
                var index = Array.IndexOf(backdrops, field.Artwork);
                Check(index is 3 or 4 && field.Cue == backdrops[index].At(backdropUpdates[index]++),
                    "the shared interpreter advances every original crystal room and exterior cue");
                if (index == 3 && walk.PresentationActors.FirstOrDefault(actor => actor.Actor.Anchor == 0xff00) is
                        { Visible: true, Position: { X: 0x8100, Y: 0x4a00 } })
                    heldCrystal = true;
            }
            Check(heldCrystal && walk.PresentationTextId == 0x1e06 && walk.Frame - reveal == 374 &&
                  backdropUpdates.SequenceEqual(new[] { 0, 0, 0, 312, 61, 0, 0, 0, 0, 0, 0 }) &&
                  walk.StageBackdropFrame is { Cue: { ScrollX: 0, ScrollY: 0 } },
                $"the crystal resolves before the original exterior line at {walk.Frame - reveal}: {string.Join(",", backdropUpdates)}");

            for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.PresentationText is null, "native exterior dialogue gates the temple collapse");
            var collapse = walk.Frame;
            while (walk.Frame - collapse < 1190 && walk.PresentationText is null)
            {
                walk.Tick(DPad.Right);
                Check(walk.ControlsLocked, "the native temple collapse remains modal");
            }
            Check(walk.PresentationTextId == 0x1e04 && walk.Frame - collapse == 1176 &&
                  ReferenceEquals(walk.StageBackdropFrame?.Artwork, backdrops[6]) &&
                  backdrops.Skip(5).Take(5).Select(track => track.Duration).SequenceEqual([61, 1114, 122, 499, 128]),
                $"the original temple collapse reaches Onox's line after {walk.Frame - collapse} updates");

            for (var tick = 0; tick < 2400 && walk.PresentationText is not null; tick++)
                walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            var black = walk.Frame;
            var arrival = 0;
            var impaJump = 0;
            while (walk.Frame - black < 690 && walk.PresentationText is null)
            {
                walk.Tick(DPad.Right);
                if (arrival == 0 && walk.Room.Address == new LayoutAddress(0, 0xb6))
                    arrival = walk.Frame - black;
                if (walk.Audio.Effects.Contains((byte)0x53))
                    impaJump = walk.Frame - black;
                Check(walk.ControlsLocked && !walk.HasStoryFlag(0x0a), "Seasons stays locked through the handoff and Impa's approach");
            }
            Check(arrival == 180 && walk.Frame - black == 679 && walk.PresentationTextId == 0x2500 &&
                  walk.Position == new WalkingPosition(0x5800, 0x4800),
                $"Seasons enters the native room at {arrival}, then Impa speaks at {walk.Frame - black}");
            Check(walk.Audio.Music == 0x1f, "Impa arrives with the native Sadness score");
            Check(impaJump == arrival + 405, $"native Impa approach jump after 405 updates, got {impaJump - arrival}");
            VerifyFieldTextbox(walk, backdrops[^1], 0, Game.Seasons);
            for (var tick = 0; tick < 5000 && walk.PresentationText is not null; tick++)
            {
                walk.Tick(DPad.Right, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                if (tick + 1 is <= 8 or 60)
                    VerifyFieldTextbox(walk, backdrops[^1], tick + 1, Game.Seasons);
            }
            var final = walk.Frame;
            while (walk.Frame - final < 140 && !walk.HasStoryFlag(0x0a))
            {
                walk.Tick(DPad.Right);
                var age = walk.Frame - final;
                Check(walk.Audio.Music == (age < 57 ? 0x1f : 3) &&
                      walk.Audio.MasterLevel == (age < 57 ? 7 - age / 8 : 7),
                    $"Seasons fades out that score and starts the overworld on original update 57, at {age}: " +
                    $"track {walk.Audio.Music:x2} gain {walk.Audio.MasterLevel}");
            }
            Check(walk.Frame - final == 129 && walk.HasStoryFlag(0x0a) && walk.RoomFlags == 0x50 &&
                  walk.SceneSeason == Season.Winter && walk.RoomFlagsAt(new(0, 0x98)) == 0xd0 &&
                  walk.Room.Address == new LayoutAddress(0, 0xb6) && walk.Position == new WalkingPosition(0x5800, 0x4800) &&
                  walk.Facing == 3 && walk.Inventory.B == InventoryItem.None && walk.RoomFollower is null,
                $"Seasons unlocks on the native post-Impa update {walk.Frame - final} in the real room");
            walk.Tick(DPad.None);
            Check(!walk.ControlsLocked, "Seasons hands input back to the admitted room");
            var saved = GameplayProgress.Decode(walk.CaptureProgress().Encode(), Game.Seasons);
            Check(saved.Landing == new PrologueLanding(new(0, 0xb6), new(0x7800, 0x4800), 2, 3),
                "Seasons reloads at the original winter house spawn point");
            var resumed = Build(Game.Seasons, [0xb6], saved.Landing.Position);
            resumed.EnableGroundEffects(initialFacing: saved.Landing.Facing);
            resumed.RestoreProgress(saved);
            resumed.Tick(DPad.None);
            Check(resumed.Room.Address == saved.Landing.Room && resumed.SceneSeason == Season.Winter &&
                  resumed.HasStoryFlag(0x0a) && resumed.RoomFlagsAt(new(0, 0x98)) == 0xd0,
                "Seasons restores the winter handoff, finished story and camp progression");


            var motionProof = new[]
            {
                (629, "0C83B5450B41B1A1280FD37E2D17BA6F9F9E78C08D272DBF2CA69ED7C2766E54"),
                (134, "7119E35FCAC790FC5426A77E8D9253143ACB6CADDD4E6EE68B1E38B7C6855F1B"),
                (353, "A1F8D0B253D6FD7B2487DCEC3B117C518C3BDAA66044764A3C49089047471FE5"),
            };
            for (var index = 0; index < motionProof.Length; index++)
            {
                var stage = presentation.Beats[index + 5];
                var (duration, digest) = motionProof[index];
                Check(stage.Duration == duration, $"native cue beat {index + 1} duration");
                var player = stage.Actors.Single(actor => actor.Anchor == StageActor.Player);
                var tornado = stage.Actors.Single(actor => actor.Anchor == 0xfffe);
                using var track = new MemoryStream(duration * 10);
                using var data = new BinaryWriter(track);
                for (var age = 0; age < duration; age++)
                {
                    Append(player.At(age));
                    Append(tornado.At(age));
                }
                Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(track.ToArray())) == digest,
                    $"all {duration} native Link and tornado fixed-point poses in beat {index + 1}");

                void Append(RoomActorPose actor)
                {
                    data.Write(actor.Position.X);
                    data.Write(actor.Position.Y);
                    data.Write((byte)(actor.Visible ? 1 : 0));
                }
            }


            void Talk(ushort text, byte prior, byte after)
            {
                walk.Tick(DPad.None);
                walk.Tick(DPad.None, ItemButtons.A);
                Check(walk.NpcTextId == text && walk.NpcCues == prior,
                    $"Seasons opens {text:x4} at x={walk.Position.X >> 8} y={walk.Position.Y >> 8} facing={walk.Facing}, mask still {prior:x2}");
                for (var i = 0; i < 2000 && walk.NpcText is not null; i++)
                    walk.Tick(DPad.None, i % 2 == 0 ? ItemButtons.None : ItemButtons.A);
                walk.Tick(DPad.None);
                Check(walk.NpcText is null && walk.NpcCues == after, $"Seasons closes {text:x4} and updates mask {after:x2}");
            }

            void Scroll(DPad direction, LayoutAddress destination)
            {
                for (var update = 0; update < 240 && (walk.Room.Address != destination || walk.ControlsLocked); update++)
                    walk.Tick(direction);
                Check(walk.Room.Address == destination && !walk.ControlsLocked, $"Camp route scrolls to {destination}");
            }

            void Move(DPad direction, int target)
            {
                bool Reached() => direction switch
                {
                    DPad.Right => (walk.Position.X >> 8) >= target,
                    DPad.Left => (walk.Position.X >> 8) <= target,
                    DPad.Down => (walk.Position.Y >> 8) >= target,
                    _ => (walk.Position.Y >> 8) <= target,
                };
                for (var i = 0; i < 150 && !Reached(); i++)
                    walk.Tick(direction);
                Check(Reached(), $"Seasons waypoint {direction} to {target}: x={walk.Position.X >> 8} y={walk.Position.Y >> 8}");
            }
        }

        void VerifyImpaEntryMusic()
        {
            var walk = Build(Game.Ages, [0x7a, 0x6a], new(0x4800, 0x0600));
            EnableScrollMusic(walk, Game.Ages);
            for (var update = 0; update < 80 && walk.Room.Address.Index == 0x7a; update++)
                walk.Tick(DPad.Up);
            Check(walk.Room.Address.Index == 0x6a && walk.Audio is { Music: 0, MusicRevision: 0 },
                "Impa's music doesn't start on the arrival update");
            walk.Tick(DPad.None);
            Check(walk.Audio is { Music: 0x0f, MusicVolume: 3, MusicRevision: 1 },
                "Impa's music starts one update after the original room handoff");
        }

        void VerifyFirstApproachMusic()
        {
            var walk = Build(Game.Ages, [0x59, 0x49], new(0x3700, 0x0600));
            EnableScrollMusic(walk, Game.Ages);
            walk.Audio.Submit(0x0f);
            var priorRevision = walk.Audio.MusicRevision;
            for (var update = 0; update < 32 && walk.Scrolling is null; update++)
                walk.Tick(DPad.Up);
            Check(walk.Scrolling is not null, "Ages starts the first meadow approach scroll");
            for (var age = 0; age <= 42; age++)
            {
                Check(walk.Audio.Music == (age < 4 ? 0x0f : 0x08) &&
                    walk.Audio.MusicRevision == priorRevision + (age < 4 ? 0 : 1) &&
                    walk.Audio.MusicVolume == (age < 4 ? 3 : 2),
                    $"Ages meadow cue and gain at scroll +{age}");
                walk.Tick(DPad.None);
            }
            Check(walk.Room.Address.Index == 0x49, "Ages enters Nayru's approach without restarting the cue");
        }

        void EnableScrollMusic(LogicalRoomWalk walk, Game game)
        {
            var name = game.ToString().ToLowerInvariant();
            using var timings = Open(name + ".orht");
            using var music = Open(name + "-room-music.ormu");
            using var objects = Open(name + ".orob");
            walk.EnableOpeningScrollTimings(RoomScrollTimings.Read(timings, game));
            walk.EnableAudio(RoomMusicCatalog.Read(music, game), RoomObjectCatalog.Read(objects, game));
        }

        void VerifyReturnScroll(Game game, byte home, byte scene, WalkingPosition position, DPad enter, DPad leave,
            int firstScroll, int exitScroll, int repeatScroll, int release)
        {
            var walk = Build(game, [home, scene], position);
            EnableScrollMusic(walk, game);
            walk.Tick(DPad.None);
            var revision = walk.Audio.MusicRevision;
            Cross(enter, scene, firstScroll, release, game == Game.Ages ? 6 : 5, 2, 3);
            Cross(leave, home, exitScroll, 0, game == Game.Ages ? 4 : exitScroll + 2, 3, 2);
            Cross(enter, scene, repeatScroll, release, 5, 2, 3);

            void Cross(DPad direction, byte destination, int duration, int handoff, int gainAge, byte before, byte after)
            {
                for (var update = 0; update < 32 && walk.Scrolling is null; update++)
                    walk.Tick(direction);
                Check(walk.Scrolling is not null, $"{game} starts the opening scroll to ${destination:x2}");
                for (var age = 0; age <= Math.Max(duration, gainAge); age++)
                {
                    if (age != 0)
                        walk.Tick(DPad.None);
                    Check(walk.Audio.Music == 8 && walk.Audio.MusicRevision == revision &&
                        walk.Audio.MusicVolume == (age < gainAge ? before : after),
                        $"{game} native music gain and unchanged playback to ${destination:x2} at +{age}");
                    Check((walk.Scrolling is null) == (age >= duration),
                        $"{game} camera handoff to ${destination:x2} at native update {age}/{duration}");
                }
                Check(walk.Room.Address.Index == destination, $"{game} opening room address");
                for (var age = 0; age < handoff; age++)
                {
                    Check(walk.HasScrollHandoff, $"{game} still holds input after loading");
                    walk.Tick(DPad.None);
                }
                Check(!walk.HasScrollHandoff, $"{game} returns input at the native update");
            }
        }

        LogicalRoomWalk Build(Game game, byte[] indices, WalkingPosition position, RoomVramPatch? patch = null, byte group = 0)
        {
            var name = game.ToString().ToLowerInvariant();
            using var layoutBytes = Open(name + ".orly");
            using var tileBytes = Open(name + ".orat");
            using var movement = Open(name + ".orwk");
            using var edges = Open(name + ".orst");
            using var warps = Open(name + ".orwp");
            var layouts = LayoutPack.Read(layoutBytes, game);
            var tilesets = RoomTilesetCatalog.Read(tileBytes, game);
            var rooms = new Dictionary<LayoutAddress, LogicalRoomGround>();
            foreach (var index in indices)
            {
                var room = new LayoutAddress(group, index);
                var selection = game == Game.Ages ? tilesets.AgesRoom(group, index, false) : tilesets.SeasonsRoom(group, index, group == 0 && index == 0xb6 ? Season.Winter : Season.Spring);
                using var properties = Open($"{name}-metatiles-{MetatileProperties.Key(selection)}.ormt");
                var (collision, terrain) = MetatileProperties.Read(properties, game, selection).Compose(layouts.Get(selection.Layout), false);
                if (game == Game.Seasons && index == 0x98 && patch is not null)
                    collision = patch.ApplyCollision(collision);
                rooms.Add(room, new(room, selection.Tileset, collision, terrain) { DungeonIndex = selection.DungeonIndex });
            }
            var result = new LogicalRoomWalk(GroundWalking.Read(movement, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), address => rooms.GetValueOrDefault(address), rooms[new(group, indices[0])], position);
            result.EnableGroundEffects();
            return result;
        }

        FileStream Open(string file) => File.OpenRead(Path.Combine(directory, file));

        static void Check(bool success, string field)
        {
            if (!success)
                throw new InvalidDataException($"Original opening story differs: {field}.");
        }
    }
}
