namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSpringBloomRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                const byte group = 0, room = 0x7c, spring = 0, summer = 1;
                const int activeGroup = 0xcc49, activeRoom = 0xcc4c, modifier = 0xcc4e, scrollMode = 0xcd00;
                const int signal = 0xccc3, warpLock = 0xcc88, disabled = 0xcca4, forceState = 0xcc6a,
                    animationRequest = 0xcc6b, inAir = 0xcc77;
                const int flower = 0xd240, state = 4, visible = 0x1a, counter = 0x20, parameter = 0x21;
                const int linkState = 0xd004, substate = 0xd005, timer = 0xd006, y = 0xd00a, x = 0xd00c,
                    z = 0xd00e, speedZ = 0xd014, animation = 0xd030;
                const int forced = 8, launch = 6, normal = 1, right = 0x10, launchWindow = 180, closeWindow = 52;
                Replay(summer, false);
                Replay(spring, true);
                Replay(spring, false);
                CrossBoundary(0x53, 0x28);
                CrossBoundary(0x11, 0x68);
                ReplayBoy(spring, new Vector2(0x58, 0x38), approach: false);
                ReplayBoy(spring, new Vector2(0x44, 0x62), approach: true);
                // Approach from the west to avoid the closed flower tile on his east.
                ReplayBoy(summer, new Vector2(0x34, 0x66), approach: true);

                void ReplayBoy(byte season, Vector2 start, bool approach)
                {
                    // group0Mapc6ObjectData dispatches the flower before the running boy.
                    const byte village = 0xc6, boyId = 0x3e;
                    const int boy = 0xd300, id = 0x41, phase = 0x45, pause = 0x77, walkingNorth = 7;
                    const int boyY = boy + 0x4a, boyX = boy + 0x4c, waitUpdates = 260, escapeUpdates = 16, resumeUpdates = 24;
                    const int left = 0x20, approachUpdates = 16, holdUpdates = 8, passUpdates = 24;
                    var rom = Enter(village, season, start);
                    int update = 0;
                    bool paused = false, resumed = false;
                    if (approach)
                    {
                        Step(approachUpdates, true);
                        int stoppedX = rom.Word(boyX);
                        if (season == summer)
                        {
                            // interactionAnimateAsNpc calls objectPreventLinkFromPassing.
                            const int combinedRadius = 12;
                            int edge = stoppedX - combinedRadius * 256;
                            Step(passUpdates, true);
                            FailIf(rom.Word(x) != edge, $"Seasons $0:$c6 summer boy must block Link at ${edge:x4}, got ${rom.Word(x):x4}.");
                            return;
                        }
                        // The spring path pauses the runner but never pushes Link back.
                        Step(holdUpdates, false);
                        FailIf(rom[boy + pause] == 0 || rom.Word(boyX) != stoppedX,
                            "Seasons $0:$c6 boy must stop when Link walks into him.");
                        Step(passUpdates, true);
                        FailIf(rom.Word(x) >= stoppedX || rom.Word(boyX) != stoppedX,
                            $"Seasons $0:$c6 crossing Link X=${rom.Word(x):x4}, boy X=${rom.Word(boyX):x4}, stopped X=${stoppedX:x4}.");
                        Step(resumeUpdates, false);
                        FailIf(rom.Word(boyX) <= stoppedX, "Seasons $0:$c6 boy did not resume running east.");
                        return;
                    }
                    Step(waitUpdates, false);
                    FailIf(!paused || rom[boy + phase] != walkingNorth, "Seasons $0:$c6 boy did not wait on top of Link.");
                    int before = rom.Word(x);
                    Step(escapeUpdates, true);
                    FailIf(rom.Word(x) <= before, "Seasons $0:$c6 ROM Link must be able to walk out of the landing.");
                    Step(resumeUpdates, false);
                    FailIf(!resumed, "Seasons $0:$c6 boy did not resume his route after Link walked away.");

                    void Step(int count, bool walk)
                    {
                        bool west = approach && season == spring;
                        var movement = west ? Vector2.Left : Vector2.Right;
                        int keys = west ? left : right;
                        app.Step(count, walk ? movement : Vector2.Zero, batched: batched, afterUpdate: () =>
                        {
                            rom.UpdateLinkItems(s.FrameCounter, walk ? keys : 0, interactions: true);
                            var actor = s.Entities.EntityAdapters<SeasonsTalkNpcRoomEntity>().Single(a => a.Npc.Record.Id == boyId);
                            string at = $"Seasons $0:$c6 boy season={season} approach={approach} update {++update} batched={batched}";
                            void Compare(string field, int actual, int expected) =>
                                FailIf(actual != expected, $"{at} {field} ${actual:x2}/ROM ${expected:x2}.");
                            Compare("id", rom[boy + id], boyId);
                            Compare("phase", actor.ReadByte(phase), rom[boy + phase]);
                            if(rom[boy + phase]>=2)
                                Compare("visible", actor.Npc.NativeDrawFlags ?? -1, rom[boy + visible + 0x40]);
                            Compare("pause", actor.ReadByte(pause), rom[boy + pause]);
                            Compare("boy X", (int)(actor.Npc.Position.X * 256), rom.Word(boyX));
                            Compare("boy Y", (int)(actor.Npc.Position.Y * 256), rom.Word(boyY));
                            Compare("Link X", (int)(s.Link.PrecisePosition.X * 256), rom.Word(x));
                            Compare("Link Y", (int)(s.Link.PrecisePosition.Y * 256), rom.Word(y));
                            Compare("signal", s.Memory.ReadWramByte(signal), rom.ReadNativeByte(signal));
                            paused |= rom[boy + phase] == walkingNorth && rom[boy + pause] != 0;
                            resumed |= paused && rom[boy + pause] == 0 && rom[boy + phase] > walkingNorth;
                        });
                    }
                }

                BraceletRom Enter(byte source, byte season, Vector2 start)
                {
                    s.LoadRoom(source, season, group: group);
                    s.Link.WarpTo(start);
                    s.Link.Face(Vector2I.Up);
                    var rom = new BraceletRom(s.Room, s.Link.PrecisePosition, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                    rom.LoadSave(s.Save);
                    rom.InitializeWalkingAnimation();
                    rom.SetNativeByte(activeGroup, group);
                    rom.SetNativeByte(activeRoom, source);
                    rom.SetNativeByte(modifier, season);
                    rom.SetNativeByte(scrollMode, 1);
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, source));
                    return rom;
                }

                void CrossBoundary(byte source, int flowerX)
                {
                    const int north = 0x10, flowerY = 0x28, timeout = 240;
                    const int boundaryX = 0xcd0c, boundaryY = 0xcd0d, phase = 0xcd04, direction = 0xcd02;
                    const int requested = 4, idle = 2, animCounter = 0xd020, animFrame = 0xd031;
                    var graphics = new ScreenTransitionGraphicsDatabase(s.Rooms.AssetRoot);
                    int Unique(OracleRoomData data) => graphics.ForTileset(data.TilesetId, data.TilesetStateModifier).Unique |
                        (data.LoadsUniqueGraphicsAfterScroll ? 0x80 : 0);
                    var rom = Enter(source, spring, new Vector2(flowerX, flowerY));
                    int outgoing = Unique(s.Room);
                    rom[boundaryX] = (byte)(s.Room.Width - 6);
                    rom[boundaryY] = (byte)(s.Room.Height - 7);
                    ScrollRom? scroll = null;
                    int update = 0;
                    bool landed = false;
                    app.Step(timeout, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        if (landed) return;
                        string at = $"Seasons ${source:x2} launch update {++update}";
                        rom.UpdateLinkItems(s.FrameCounter, 0, interactions: scroll == null);
                        if (scroll == null)
                        {
                            rom.AdvanceScreenBoundary();
                            if (rom[scrollMode] == requested)
                            {
                                FailIf(s.Room.Id != source - north || rom[direction] != ObjectDirection.Up, $"{at} wrong destination.");
                                scroll = new ScrollRom(false, rom[direction], rom.Word(x), rom.Word(y), Unique(s.Room), outgoing, OracleGame.Seasons);
                                rom.BeginScroll();
                                rom.CopyRoom(s.Room);
                                rom.SetNativeByte(activeRoom, (byte)s.Room.Id);
                            }
                        }
                        else if (scroll[phase] != idle)
                        {
                            scroll.Update();
                            rom.Word(x, scroll.Word(x));
                            rom.Word(y, scroll.Word(y));
                            if (scroll[phase] == idle) rom[scrollMode] = 1;
                        }
                        var position = s.Link.PrecisePosition;
                        FailIf(s.Transitions.ScrollActive != (scroll != null && scroll[phase] != idle) ||
                            ((int)(position.X * 256) & 0xffff) != rom.Word(x) || ((int)(position.Y * 256) & 0xffff) != rom.Word(y) ||
                            s.Link.ItemCreationZFixed != (short)rom.Word(z) || s.Link.SpringLaunchActive != (rom[linkState] == launch) ||
                            s.Memory.ReadField("wWarpsDisabled") != rom.ReadNativeByte(warpLock),
                            $"{at} position {position}/{rom.Word(x)/256f},{rom.Word(y)/256f}, scroll={s.Scrolling}, Link=${rom[linkState]:x2}.");
                        if (rom[linkState] == launch)
                            FailIf(s.Memory.ReadWramByte(substate) != rom[substate] ||
                                s.Memory.ReadWramByte(animCounter) != rom[animCounter] || s.Memory.ReadWramByte(animFrame) != rom[animFrame],
                                $"{at} animation counter {s.Memory.ReadWramByte(animCounter)}/{rom[animCounter]}, frame {s.Memory.ReadWramByte(animFrame)}/{rom[animFrame]}.");
                        landed = scroll != null && scroll[phase] == idle && rom[linkState] == normal;
                    });
                    FailIf(!landed || s.Room.Id != source - north || s.Memory.ReadField("wWarpsDisabled") != 0,
                        $"Seasons ${source:x2} landed={landed} room=${s.Room.Id:x2} at {s.Link.Position}, substate={s.Memory.ReadWramByte(substate)}.");
                }

                void Replay(byte season, bool leave)
                {
                    // Offset from the flower so Link.xh must snap while both low bytes survive.
                    var rom = Enter(room, season, new Vector2(90.5f, 89.25f));
                    var link = s.Link;
                    var sounds = s.Sound.AttachPlayRequestAudit();
                    s.Sound.ClearPlayRequestAudit();
                    rom.ClearSounds();
                    static bool FlowerCue(int cue) => cue is SoundId.SndBombLand or SoundId.SndJump;
                    int update = 0;
                    bool closed = false, held = false, released = false, jumped = false, landed = false;
                    string scenario = $"Seasons $0:$7c INTERAC$9c season {season} leave={leave} batched={batched}";
                    Step(1);
                    if (season != spring) return;
                    if (leave)
                    {
                        Step(closeWindow, walk: true);
                        FailIf(!closed || held || rom[flower + state] != 1, $"{scenario} did not cancel.");
                        return;
                    }
                    Step(launchWindow);
                    FailIf(!closed || !held || !released || !jumped || !landed || rom[flower + state] != 1,
                        $"{scenario} missing launch or reset.");
                    float before = link.Position.X;
                    Step(3, walk: true);
                    FailIf(link.Position.X <= before, $"{scenario} Link did not regain control.");

                    void Step(int count, bool walk = false)
                    {
                        app.Step(count, walk ? Vector2.Right : Vector2.Zero, batched: batched, afterUpdate: () =>
                        {
                            rom.UpdateLinkItems(s.FrameCounter, walk ? right : 0, interactions: true);
                            update++;
                            void Compare(string field, int actual, int expected) =>
                                FailIf(actual != expected, $"{scenario} update {update} {field} ${actual:x2}/ROM ${expected:x2}.");
                            var actor = s.Entities.EntityAdapters<SeasonsNpcSpringBloomRoomEntity>().SingleOrDefault();
                            Compare("present", actor == null ? 0 : 1, rom[flower] == 0 ? 0 : 1);
                            if (season != spring)
                            {
                                FailIf(actor != null, $"{scenario} did not delete outside spring.");
                                return;
                            }
                            var npc = (NpcCharacter)actor!.Node;
                            Compare("flower", actor.State, rom[flower + state]);
                            Compare("counter", npc.CurrentAnimationCounter, rom[flower + counter]);
                            Compare("parameter", npc.CurrentAnimationParameter, rom[flower + parameter]);
                            Compare("priority", ObjectDrawPriority.ToVisibleBucket(npc.ZIndex), rom[flower + visible] & 3);
                            Compare("always update", actor.UpdatesDuringRoomEntityFreeze ? 1 : 0, rom[flower] >> 7);
                            Compare("signal", s.Memory.ReadWramByte(signal), rom.ReadNativeByte(signal));
                            Compare("disabled", s.DisabledObjects, rom.ReadNativeByte(disabled));
                            Compare("warps", s.Memory.ReadField("wWarpsDisabled"), rom.ReadNativeByte(warpLock));
                            Compare("force", s.Memory.ReadField("wLinkForceState"), rom.ReadNativeByte(forceState));
                            Compare("wcc50", s.Memory.ReadField("wcc50"), rom.ReadNativeByte(animationRequest));
                            Compare("air", s.Memory.ReadField("wLinkInAir"), rom.ReadNativeByte(inAir));
                            FailIf(!sounds.Requests.Where(FlowerCue).SequenceEqual(rom.Sounds.Where(FlowerCue)),
                                $"{scenario} update {update} flower or jump sound timing differs.");
                            Compare("Link", link.SpringLaunchActive ? launch : link.NativeState08Active ? forced : normal, rom[linkState]);
                            Compare("X", (int)(link.PrecisePosition.X * 256), rom.Word(x));
                            Compare("Y", (int)(link.PrecisePosition.Y * 256), rom.Word(y));
                            Compare("Z", link.ItemCreationZFixed, (short)rom.Word(z));
                            if (rom[linkState] != normal)
                            {
                                Compare("substate", s.Memory.ReadWramByte(substate), rom[substate]);
                                Compare("animation", s.Memory.ReadWramByte(animation), rom[animation]);
                            }
                            if (rom[linkState] == launch)
                            {
                                Compare("body height", (int)link.BodyDrawOffsetY, (short)rom.Word(z) >> 8);
                                if (rom[substate] != 0)
                                {
                                    const int speed = 0xd010, angle = 0xd009;
                                    Compare("speed", link.NativePlanarSpeed, rom[speed]);
                                    Compare("angle", link.NativePlanarAngle, rom[angle]);
                                    FailIf(link.PatchCollisionsEnabled, $"{scenario} active collisions in flight.");
                                }
                                Compare("timer", s.Memory.ReadWramByte(timer), rom[timer]);
                                if (rom[substate] == 3) Compare("speedZ", link.TopDownAirSpeedZ, (short)rom.Word(speedZ));
                            }
                            closed |= rom[flower + state] == 2;
                            held |= rom[linkState] == forced;
                            released |= rom[linkState] == launch;
                            jumped |= released && rom.Word(z) != 0;
                            landed |= jumped && rom[linkState] == normal;
                        });
                    }
                }
            }
            finally { root.Free(); }
        }
    }
}
