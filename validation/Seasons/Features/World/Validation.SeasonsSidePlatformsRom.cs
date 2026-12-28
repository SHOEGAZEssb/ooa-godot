namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSidePlatformsRom()
    {
        const int platformId = 0xa1, firstSlot = 2, interaction = 0xd040, pageSize = 0x100;
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(platformId);
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            // group1:$54 warps to group7:$e2, whose canonical object stream is group5Mape2.
            // enter again on the opposite platform after visiting the other side-view rooms.
            Replay(7, 0xe2, 0x7025, 2, new(0x5a, 0x39), rider: 0);
            Replay(7, 0xe3, 0x702f, 1, new(120, 24));
            Replay(6, 0x5c, 0x740d, 2, new(40, 24));
            Replay(6, 0x84, 0x757c, 2, new(24, 24));
            Replay(6, 0xa9, 0x769c, 2, new(216, 24));
            Replay(7, 0x5c, 0x79fb, 1, new(40, 24));
            Replay(7, 0xe2, 0x7025, 2, new(0xa6, 0x39), rider: 1);

            void Replay(int group, int room, int stream, int count, Vector2 start, int rider = -1)
            {
                string context = $"Seasons ${group:x}:${room:x2} INTERAC $a1 batch={batched}";
                s.DebugTravel(group, room);
                var platforms = s.Entities.Entities<MovingSideScrollPlatformRoomEntity>()
                    .OrderBy(s.Entities.InteractionSlot).ToArray();
                FailIf(platforms.Length != count || s.Entities.PlayerRidingObject,
                    $"{context} expected {count} fresh platforms, got {platforms.Length}, riding={s.Entities.PlayerRidingObject}.");
                // stage Link over the deck in $e2 and on the arrival ladder elsewhere.
                s.Link.WarpTo(start);
                var rom = new BraceletRom(s.Room, start, 2, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcc49, (byte)group);
                rom.SetNativeByte(0xcc4a, 1);
                rom.SetResidentObjectGraphics(1, 0x57);
                // $7:$e3 places the Gasha Seed producer before the platform and allocates its child after it.
                int platformSlot = room == 0xe3 ? firstSlot + 1 : firstSlot;
                if (rider >= 0 || room == 0xe3)
                {
                    rom.SetResidentObjectGraphics(2, 0x5d);
                    rom.ParseObjectAddress(stream);
                }
                else
                {
                    // isolate the consecutive $02 rows from the enemy producers.
                    const int bank = 0x11, bankSize = 0x4000, rowBytes = 4;
                    int offset = bank * bankSize + stream % bankSize + 1;
                    var rows = ValidationRom.LoadCleanUs(OracleGame.Seasons).Span.Slice(offset, count * rowBytes);
                    rom.ParseObjectStream([0xf2, .. rows, 0xff]);
                }
                int tick = 0;
                int[] initialPointers = new int[count];
                int[] previousPointers = new int[count];
                bool[] looped = new bool[count];
                const int walkUpdates = 2;
                void Compare()
                {
                    tick++;
                    if (rider >= 0)
                        rom.UpdateLinkItems(tick, tick <= walkUpdates ? 0x10 : 0, interactions: true);
                    else
                        rom.AdvanceInteractions(tick);
                    for (int i = 0; i < count; i++)
                    {
                        var actor = platforms[i];
                        int slot = platformSlot + i, at = interaction + slot * pageSize;
                        Vector2 expected = new(rom.Word(at + 12) / 256f, rom.Word(at + 10) / 256f);
                        string label = $"{context} subid ${rom[at + 2]:x2} slot {slot} update {tick}";
                        // var30 points just past the selected two-byte command, including after ms_loop.
                        int pointer = rom.Word(at + 0x30);
                        if (tick == 1) initialPointers[i] = pointer;
                        if (pointer < previousPointers[i]) looped[i] = true;
                        previousPointers[i] = pointer;
                        FailIf(pointer != initialPointers[i] + actor.CommandIndex * 2,
                            $"{label} command {actor.CommandIndex}, ROM pointer ${pointer:x4} from ${initialPointers[i]:x4}.");
                        FailIf(rom[at + 1] != platformId || s.Entities.InteractionSlot(actor) != slot ||
                            actor.PrecisePosition != expected || actor.CurrentAnimationIndex != rom[at + 8] ||
                            actor.LinkRiding != (rom[at + 0x34] != 0) || actor.WaitCounter != rom[at + 6],
                            $"{label} XY {actor.PrecisePosition}/{expected}, riding {actor.LinkRiding}/{rom[at + 0x34]}, wait {actor.WaitCounter}/{rom[at + 6]}.");
                        if (tick == 1)
                            CompareSeasonsInteractionPixels(rom, graphics, actor.CurrentTexture, actor.CurrentDrawOffset, at, label, tileBase);
                    }
                    if (rider < 0) return;
                    Vector2 link = new(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f);
                    FailIf(s.Link.PrecisePosition != link || s.Entities.PlayerRidingObject != (rom.ReadNativeByte(0xccb0) != 0),
                        $"{context} update {tick} Link {s.Link.PrecisePosition}/{link}, rider page ${rom.ReadNativeByte(0xccb0):x2}.");
                }
                if (rider >= 0) app.Step(walkUpdates, Vector2.Right, batched: batched, afterUpdate: Compare);
                // $0c traverses 208 pixels at half a pixel per update, plus four turns.
                app.Step(432, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(looped.Contains(false), $"{context} did not complete all movement loops.");
                FailIf(rider >= 0 && !platforms[rider].LinkRiding, $"{context} rider {rider} lost during the loop.");
            }
        });
    }
}
