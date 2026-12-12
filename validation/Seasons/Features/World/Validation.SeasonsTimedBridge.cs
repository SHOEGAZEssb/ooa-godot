using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private async Task ValidateSeasonsTimedBridgeOwlRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            session.DebugTravel(4, 0xe7);
            CompareOwlHintRom(root, 0x391d, "Blue seeds will\ngive you speed.");
            var app = new ApplicationValidationFixture(root);
            for (int i = 0; i < 240 && !session.Dialogue.IsPageComplete; i++) app.Step(1, Vector2.Zero);
            FailIf(!session.Dialogue.IsPageComplete, "The Spool Swamp owl hint must finish printing.");
            await CaptureSeasonsOpeningScreen("spool-swamp-owl", root.GetViewport());
        }
        finally { root.Free(); }
    }

    private async Task ValidateSeasonsTimedBridgeRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Save.SetRoomFlag(3, 0xb5, SeasonsFloodgateRoomEntity.PoolDrained);
                s.LoadRoom(0x62, 0);
                s.Link.WarpTo(PackedPosition(0x27));
                app.Step(100, Vector2.Zero, batched: batched);
                const byte buttonPosition = 0x6b, owlPosition = 0x48;
                var room = s.Room;
                FailIf(room.Group != 4 || room.Id != 0xe7 || s.Link.Position != PackedPosition(0x4a),
                    $"Drained pool stairs led to {room.Group}:{room.Id:x2} at {s.Link.Position}.");
                var button = s.Entities.Entities<GroundButtonRoomEntity>().Single();
                var owl = s.Entities.Entities<OwlStatueRoomEntity>().Single();
                FailIf(button.PackedPosition != buttonPosition || !button.Reusable || owl.Position != PackedPosition(owlPosition),
                    "Seasons $4:e7 must place the reusable button and the owl from its nested object stream.");

                var native = new BraceletRom(room, s.Link.Position, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native[0xcc2d] = (byte)room.Group;
                native[0xcd00] = 1;
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(room.Group, room.Id));
                var sounds = s.Sound.AttachPlayRequestAudit();
                native.ClearSounds();
                const int triggers = 0xccba, buttonPressed = 0xd0f0, layout = 0xcf00, collisions = 0xce00;
                const byte bridge = 0x6d, pit = 0xfd;
                byte[] positions = [buttonPosition, owlPosition, 0x65, 0x64, 0x63];
                int updates = 0, writes = 0;
                byte[] previous = positions.Select(p => room.Layout[p]).ToArray();
                void Compare()
                {
                    // Replay Link's position at the native object boundary. The ROM
                    // owns both the PART pressure check and INTERAC $dc:$00.
                    native[0xd00d] = (byte)s.Link.Position.X;
                    native[0xd00b] = (byte)s.Link.Position.Y;
                    native[0xd00f] = (byte)s.Link.ObjectZHigh;
                    // bank0.updateAllObjects publishes PART triggers before interactions.
                    native.AdvanceParts();
                    native.AdvanceInteractions(s.FrameCounter);
                    native.AdvanceChangedTiles();
                    string context = $"Seasons $4:e7 update {++updates}, Link={s.Link.Position}, batched={batched}";
                    FailIf(button.Pressed != (native[buttonPressed] != 0) || s.Entities.ActiveTriggers != native.ReadNativeByte(triggers),
                        $"{context}: button state or trigger differs from ROM.");
                    for (int i = 0; i < positions.Length; i++)
                    {
                        byte p = positions[i];
                        int collision = room.GetTerrainInfo(PackedPosition(p)).Collision;
                        FailIf(room.Layout[p] != native[layout + p] || collision != native[collisions + p],
                            $"{context}: ${p:x2} tile ${room.Layout[p]:x2}/${native[layout+p]:x2}, collision {collision}/{native[collisions+p]}.");
                        if (room.Layout[p] != previous[i] && room.Layout[p] is bridge or pit) writes++;
                        previous[i] = room.Layout[p];
                    }
                    // Shallow water also plays the button's splash during Link's movement pass.
                    FailIf(sounds.Requests.Count(cue => cue == SoundId.SndPoof) != native.Sounds.Count(cue => cue == SoundId.SndPoof),
                        $"{context}: puff timing differs, port [{string.Join(',',sounds.Requests)}], ROM [{string.Join(',',native.Sounds)}].");
                }
                void Step(int count, Vector2 move) => app.Step(count, move, batched: batched, afterUpdate: Compare);
                void WalkToButton()
                {
                    writes = 0;
                    for (int i = 0; i < 32 && !button.Pressed; i++) Step(1, Vector2.Right);
                    FailIf(!button.Pressed, $"Seasons $4:e7 Link could not walk onto the button from {s.Link.Position}.");
                }

                for (int i = 0; i < 48 && s.Link.Position.Y < button.Position.Y; i++) Step(1, Vector2.Down);
                WalkToButton();
                Step(250, Vector2.Zero);
                FailIf(!button.Pressed || writes != 6 || room.Layout[0x65] != pit,
                    "Holding the button must produce exactly one extension and retraction.");
                Step(10, Vector2.Left);
                FailIf(button.Pressed, "Leaving the button must reset its trigger.");

                // Force func_6744 to fail once in each direction. The short-lived
                // marks free their slots well before counter1 counts back to zero.
                const int interactionBase = 0xd040, slotStride = 0x100, state = 4, counter1 = 6;
                var controller = s.Entities.EntityAdapters<SeasonsTimedBridgeRoomEntity>().Single();
                int bridgeSlot = interactionBase + s.Entities.InteractionSlots.RequireIndex(controller) * slotStride;
                void CheckFullPool(byte first, byte next, byte tile)
                {
                    const byte lifetime = 8;
                    const int id = 1, yHigh = 0x0b, xHigh = 0x0d;
                    var position = PackedPosition(0x71);
                    while (s.Entities.InteractionSlotAvailable)
                    {
                        var mark = s.Entities.TryCreateInteractionEntity(
                            new ExclamationMarkSpawn(position, Duration: lifetime, PlaySound: false))!;
                        int slot = interactionBase + s.Entities.InteractionSlots.RequireIndex(mark) * slotStride;
                        native[slot] = 1;
                        native[slot + id] = InteractionId.ExclamationMark;
                        native[slot + counter1] = lifetime;
                        native[slot + yHigh] = (byte)position.Y;
                        native[slot + xHigh] = (byte)position.X;
                    }
                    int before = writes;
                    int Poofs() => sounds.Requests.Count(cue => cue == SoundId.SndPoof);
                    int poofs = Poofs();
                    Step(1, Vector2.Zero);
                    FailIf(writes != before + 1 || room.Layout[first] != tile || Poofs() != poofs ||
                        s.Entities.Entities<StationaryDebrisEffect>().Any() ||
                        native[bridgeSlot + counter1] != 0 || s.Entities.InteractionSlotAvailable,
                        $"Full pool must still write ${tile:x2} at ${first:x2} without a puff or timer reload.");
                    Step(byte.MaxValue, Vector2.Zero);
                    FailIf(!s.Entities.InteractionSlotAvailable || writes != before + 1 || Poofs() != poofs ||
                        native[bridgeSlot + counter1] != 1,
                        $"Freeing slots early must not retry the puff or change ${next:x2} within 255 updates.");
                    Step(1, Vector2.Zero);
                    FailIf(writes != before + 2 || room.Layout[next] != tile || Poofs() != poofs + 1,
                        $"The next tile at ${next:x2} must change with a puff on update 256.");
                }
                WalkToButton();
                CheckFullPool(0x65, 0x64, bridge);
                const byte retract = 4;
                for (int i = 0; i < 128 && native[bridgeSlot + state] != retract; i++) Step(1, Vector2.Zero);
                FailIf(native[bridgeSlot + state] != retract, "Bridge did not reach the first retraction.");
                CheckFullPool(0x63, 0x64, pit);
                Step(80, Vector2.Zero);
                FailIf(writes != 6 || room.Layout[0x65] != pit, "The full-pool cycle must finish normally.");
                Step(10, Vector2.Left);
                EnsureSeedSatchel(s.Inventory);
                s.Inventory.GiveTreasure(TreasureId.PegasusSeeds, 0x20);
                s.Inventory.SelectSatchelSeeds(2);
                s.Inventory.EquipB(TreasureId.SeedSatchel);
                WalkToButton();
                app.Step(1, Vector2.Zero, held: ["item"], pressed: ["item"], afterUpdate: Compare);
                Step(40, Vector2.Left);
                FailIf(writes != 3 || room.Layout[0x63] != bridge, "A new press must extend the entire bridge after release.");
                await CaptureSeasonsOpeningScreen("spool-swamp-bridge", root.GetViewport());
                for (int i = 0; i < 60 && s.Link.Position.X > PackedPosition(0x62).X; i++) Step(1, Vector2.Left);
                FailIf(room.GetPackedPosition(s.Link.Position) != 0x62 || s.Link.ObjectZHigh != 0,
                    $"Pegasus crossing did not reach the west bank, Link={s.Link.Position}.");
                Step(180, Vector2.Zero);
                FailIf(writes != 6 || room.Layout[0x65] != pit, "The bridge must retract behind Link.");
            }
            finally { root.Free(); }
        }
    }
}
