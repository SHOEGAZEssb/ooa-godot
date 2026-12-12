using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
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
                EnsureSeedSatchel(s.Inventory);
                s.Inventory.GiveTreasure(TreasureId.PegasusSeeds, 0x20);
                s.Inventory.SelectSatchelSeeds(2);
                s.Inventory.EquipB(TreasureId.SeedSatchel);
                WalkToButton();
                app.Step(1, Vector2.Zero, held: ["item"], pressed: ["item"], afterUpdate: Compare);
                Step(40, Vector2.Left);
                FailIf(writes != 9 || room.Layout[0x63] != bridge, "A second press must extend the entire bridge after release.");
                await CaptureSeasonsOpeningScreen("spool-swamp-bridge", root.GetViewport());
                for (int i = 0; i < 60 && s.Link.Position.X > PackedPosition(0x62).X; i++) Step(1, Vector2.Left);
                FailIf(room.GetPackedPosition(s.Link.Position) != 0x62 || s.Link.ObjectZHigh != 0,
                    $"Pegasus crossing did not reach the west bank, Link={s.Link.Position}.");
                Step(180, Vector2.Zero);
                FailIf(writes != 12 || room.Layout[0x65] != pit, "The second crossing must retract behind Link.");
            }
            finally { root.Free(); }
        }
    }
}
