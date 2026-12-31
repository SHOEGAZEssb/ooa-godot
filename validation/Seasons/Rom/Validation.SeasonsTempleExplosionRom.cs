namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTempleExplosionRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            foreach (int initialScene in new[] { 0, 2 })
            {
                s.Entities.Clear();
                s.Signal(3, initialScene);
                var state = s.Random.CaptureState();
                var rom = new BraceletRom(s.Room, s.Link.Position, 2, s.Inventory.ActiveRing,
                    game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xff94, state.Rng1);
                rom.SetNativeByte(0xff95, state.Rng2);
                var actors = new List<(SeasonsOpeningActor Actor, int Page, int Index)>();
                for (int subid = 4; subid >= 0; subid--)
                {
                    var actor = s.Entities.TryAllocateInteraction(() =>
                        new SeasonsOpeningActor(s, 0x86, subid, Vector2.Zero, 0))!;
                    int index = s.Entities.InteractionSlots.RequireIndex(actor);
                    int page = rom.AllocateInteraction();
                    rom.SetNativeByte(page + 1, 0x86);
                    rom.SetNativeByte(page + 2, (byte)subid);
                    FailIf(page != 0xd040 + index * 256, "Temple explosion physical allocation differs.");
                    actors.Add((actor, page, index));
                }
                for (int frame = 0; frame <= 90; frame++)
                {
                    int scene = frame == 90 ? 0xff : frame < 20 ? initialScene : frame < 50 ? 3 : 0x84;
                    s.Signal(3, scene);
                    s.Memory.FrameCounter = (byte)frame;
                    rom.SetNativeByte(0xcfd3, (byte)scene);
                    foreach (var (actor, _, _) in actors) actor.AdvanceFrame();
                    rom.AdvanceInteractions(s.FrameCounter);
                    var captured = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"];
                    foreach (var (actor, page, index) in actors)
                    {
                        var slot = captured[index];
                        FailIf(slot.occupied != (rom.ReadNativeByte(page) != 0),
                            $"Temple explosion {actor.Subid} lifecycle differs at {frame}.");
                        if (slot.occupied != true) continue;
                        foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2),
                            ("state", 4), ("var03", 3), ("anim_counter", 0x20), ("anim_parameter", 0x21) })
                            FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom.ReadNativeByte(page + offset),
                                $"Temple explosion {actor.Subid} frame {frame}: {field} {value}/{rom.ReadNativeByte(page + offset)}.");
                        FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != rom.Word(page + 12) ||
                            Convert.ToInt32(slot.fields["y_fixed"]) != rom.Word(page + 10) ||
                            (bool)slot.fields["visible"] != ((rom.ReadNativeByte(page + 0x1a) & 0x80) != 0),
                            $"Temple explosion {actor.Subid} frame {frame}: actual position or flicker differs.");
                    }
                    var current = s.Random.CaptureState();
                    FailIf(current.Rng1 != rom.ReadNativeByte(0xff94) ||
                        current.Rng2 != rom.ReadNativeByte(0xff95) || current.Calls - state.Calls != rom.RandomCalls,
                        $"Temple explosion frame {frame} must preserve the real ordered RNG calls.");
                }
            }
        });
}
