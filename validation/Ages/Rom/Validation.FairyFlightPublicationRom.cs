
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateFairyFlightPublicationRom()
    {
        // source entry presets: ordinary hide/reveal, companion rescue/guide,
        // and the three reward fairies. Controller scripts are isolated here.
        foreach (var (subId, preset) in new[] { (0, 0), (0, 3), (3, 0x0f), (3, 0x14), (4, 0x11), (4, 0x12), (4, 0x13) })
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0, 0x82);
            var owner = _roomEvents.Get<FairiesWoodsEvent>(); owner.Cancel();
            var flight = ForestFairyFlight.TryCreate(owner.Context, owner.Database, preset, subId, "NativeFairyFlight")!;
            F1Retain(_entities.EntityAdapters<IRoomEntity>().Single(entity => ReferenceEquals(entity.PresentationNode, flight.Actor)));
            _player.WarpTo(new(40, 112));
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1);
            _runtimeState.SetWramByte(0xcfd2, subId == 4 ? (byte)1 : (byte)0);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 40, 112) { CompanionDispatchEnabled = true };
            native.InitializeLinkGameplay(); native[0xcc8a] = 1; native[0xcfd2] = _runtimeState.ReadWramByte(0xcfd2);
            int at = 0xd040 + _entities.InteractionSlot(flight.Actor) * 256;
            native[at] = 1; native[at + 1] = 0x49; native[at + 2] = (byte)subId; native[at + 3] = (byte)preset;
            int updates = 0, motions = 0, holds = 0, circleVisits = 0;
            byte[] expected = new byte[4];
            void Step(int count, bool text = false) => Application.StepLogicalUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                int beforeY = native.Word(at + 10), beforeX = native.Word(at + 12);
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, afterInteractions: () =>
                { for (int i = 0; i < 4; i++) expected[i] = native[0xcec0 + i]; });
                CompareFairyInteractionSlotsRom(native, $"fairy flight ${subId:x2}/${preset:x2} visit{updates + 1}, batch={batched}");
                // objectCreateInteraction and objectCreatePuff copy the
                // source's high XYZ bytes, including the fairy's height.
                foreach (var (entity, slot) in _entities.InteractionSlots.OccupiedSlots())
                {
                    if (entity is IRoomEntityLifetime { Finished: true }) continue;
                    int child = 0xd040 + slot * 256;
                    int? height = entity.PresentationNode switch
                    {
                        InteractionSparkleEffect sparkle => sparkle.ZHigh,
                        StationaryDebrisEffect puff => puff.ZHigh,
                        _ => null
                    };
                    if (height is int z)
                        FailIf(z != unchecked((sbyte)native[child + 15]),
                            $"Fairy flight ${subId:x2}/${preset:x2} visit {updates + 1}: child slot {slot} height {z} differs from native {unchecked((sbyte)native[child + 15])}.");
                }
                updates++;
                if (flight.Active)
                {
                    var capture = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][_entities.InteractionSlot(flight.Actor)];
                    foreach (var (field, value) in new (string, int)[] {
                        ("enabled",native[at]),("id",native[at+1]),("subid",native[at+2]),("var03",native[at+3]),("state",native[at+4]),
                        ("x_fixed",native.Word(at+12)),("y_fixed",native.Word(at+10)),("z_fixed",unchecked((short)native.Word(at+14))),
                        ("angle",native[at+9]),("direction",native[at+8]),("speed",native[at+0x10]),("counter1",native[at+6]),("counter2",native[at+7]),
                        ("var38",native[at+0x38]),("var39",native[at+0x39]),("var3a",native[at+0x3a]),("oam_flags",native[at+0x1c]),
                        ("visible_flags",native[at+0x1a]) })
                        FailIf(!capture.fields.TryGetValue(field,out var actual) || actual is null || Convert.ToInt32(actual)!=value,
                            $"Fairy flight ${subId:x2}/${preset:x2} visit {updates}: actual {field} {actual}/{value} differs.");
                }
                if (native[at] != 0 && (beforeY != native.Word(at + 10) || beforeX != native.Word(at + 12)) && !text) motions++;
                if (flight.Stage == (int)FairyFlightStage.Circle) circleVisits++;
                FailIf(flight.Active != (native[at] != 0) ||
                    _runtimeState.ReadWramByte(0xcfd2) != native[0xcfd2] ||
                    Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != expected[i]) ||
                    flight.Active && (unchecked((ushort)flight.YFixed) != native.Word(at + 10) ||
                        unchecked((ushort)flight.XFixed) != native.Word(at + 12) || flight.Angle != native[at + 9]),
                    $"Fairy $49:${subId:x2} preset${preset:x2} visit={updates}: native XY/angle/signal/lifetime/publication differs.");
                if (text) holds++;
            });
            Step(4);
            _dialogue.ShowMessage("Fairy flight hold.", _player.Position.Y); native[0xcba0] = 1;
            Step(3, true); _dialogue.Close(); native[0xcba0] = 0;
            int waits = 0;
            for (int limit = 0; flight.Active && limit < 1200; limit += 2)
            {
                Step(2);
                if (flight.Stage == (int)FairyFlightStage.WaitForSignal && ++waits >= 3)
                { _runtimeState.SetWramByte(0xcfd2, 0); native[0xcfd2] = 0; waits = 0; }
            }
            FailIf(flight.Active || motions < 8 || holds != 3 || subId == 3 && circleVisits < 60,
                $"Fairy fixture must exercise movement, text hold, source signal handoff and retirement; subid=${subId:x2}, motions={motions}, circle={circleVisits}.");
            owner.Cancel(); Application.StepLogicalUpdates(2, Vector2.Zero, batched: batched); _entities.Clear();
        }
    }
}
