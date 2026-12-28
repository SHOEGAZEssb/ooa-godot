namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsHeartPieceRom()
    {
        const int room = 0xd8;
        const byte x = 0x78, y = 0x18;
        CompareSeasonsStaticTreasureProducer(room, 0xff, 0x0a, TreasureId.HeartPiece, y, x, group: 0);

        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.EquipA(0);
            s.Inventory.EquipB(0);

            foreach (var (group, id, packed) in new[]
            {
                (0, 0x2d, 0x13), (0, 0xaf, 0x68), (0, 0xb1, 0x47), (0, 0xd1, 0x11),
                (5, 0xb2, 0x3b), (5, 0xc7, 0x27)
            })
            {
                s.DebugTravel(group, id);
                app.Step(1, Vector2.Zero);
                var child = s.Entities.Entities<GroundTreasurePickup>().Single();
                FailIf(child.Position != PackedPosition(packed) || child.Record.Group != group || child.Record.Room != id ||
                    s.Entities.Treasures.GetObject(child.Record.TreasureObject).TreasureId != TreasureId.HeartPiece,
                    $"Seasons ${group:x}:${id:x2} must place $60:$2b at ${packed:x2}.");
            }

            // Walk in from the Horon path with empty outgoing slots. Only state zero runs during the scroll.
            s.LoadRoom(0xd7, 0, spawn: false);
            s.Link.WarpTo(new(154, 104));
            s.Link.Face(Vector2I.Right);
            app.Step(1, Vector2.Right);
            FailIf(!s.Transitions.ScrollActive || s.Room.Id != room || s.Entities.Entities<GroundTreasurePickup>().Any(),
                "Seasons $0:$d7 -> $0:$d8 must defer $6b:$0a until the first incoming object pass.");
            var scroll = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Right, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            scroll.LoadSave(s.Save);
            scroll.SetResidentObjectGraphics(1, 0x5f);
            scroll.SetNativeByte(0xcc49, 0);
            scroll.SetNativeByte(0xcc4c, room);
            scroll[0xcd00] = 8;
            scroll.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
            app.StepLogicalUpdates(s.Transitions.ScrollTotalFrames, Vector2.Zero, afterUpdate: () =>
            {
                scroll.AdvanceInteractions(s.FrameCounter);
                var pickup = s.Entities.Entities<GroundTreasurePickup>().Single();
                int slot = s.Entities.InteractionSlot(pickup);
                int address = 0xd040 + slot * 256;
                FailIf(scroll[0xd240] != 0 || scroll[address + 1] != 0x60 || scroll[address + 0x30] != TreasureId.HeartPiece ||
                    scroll[address + 4] != 1 || pickup.State != PickupState.Spawning ||
                    pickup.Visible != ((scroll[address + 0x1a] & 0x80) != 0) || pickup.Position != new Vector2(x, y),
                    $"Seasons $0:$d8 incoming Piece of Heart in slot ${slot:x2} differs during scrolling.");
            });
            FailIf(s.Scrolling, "Seasons $0:$d8 scroll did not finish.");
        }
        finally { root.Free(); }
    }
}
