namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedBraceletScriptDropRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var fixture = new ApplicationValidationFixture(root);
                var bracelet = ((PlayerWorld)player.World).Bracelet;
                session.Entities.Clear();
                player.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                player.Inventory.EquipA(TreasureId.Bracelet);
                player.Inventory.EquipB(0);
                byte floor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                byte pot = game == OracleGame.Ages ? (byte)0xc3 : (byte)0xe5;
                Vector2 center = new(88, 56), wall = new(88, 66);
                for (int y = 40; y <= 88; y += 16)
                for (int x = 56; x <= 120; x += 16)
                    rooms.CurrentRoom.SetPositionTileAndCollision(new(x, y), floor, 0, 0);
                rooms.CurrentRoom.SetPositionTileAndCollision(center, pot, 0x0f, 0);
                rooms.CurrentRoom.SetUnderlyingMetatile(center, floor);
                player.WarpTo(wall); player.Face(Vector2I.Up);
                var native = new BraceletRom(rooms.CurrentRoom, wall, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                memory.SetWramByte(0xd033, 0); native[0xd033] = 0;

                void Step(int angle = 0xff, bool held = false, bool pressed = false, bool fullLink = false)
                {
                    fixture.Step(1, angle == 0xff ? Vector2.Zero : OracleObjectMath.StrictCardinalVector(angle),
                        held: held ? ["attack"] : [], pressed: pressed ? ["attack"] : [], batched: batched);
                    if (fullLink)
                    {
                        int key = angle == 16 ? 0x80 : 0;
                        native.UpdateLinkItems(session.Entities.FrameCounter, key | (held ? 1 : 0));
                    }
                    else native.Update(angle, held, pressed, primary: true);
                }

                Step(held: true, pressed: true);
                native.Probe();
                Step(held: true);
                FailIf(bracelet.State != BraceletState.GrabbingWall, $"{game}: partial-lift fixture must grab the wall.");
                for (int visit = 0; visit < 11; visit++) Step(16, held: true);
                // The full Link visit re-enables collisionType after checkUseItems.
                Step(fullLink: true);
                FailIf(bracelet.State != BraceletState.Lifting || bracelet.LiftedObject is null || native[0xdc04] != 2,
                    $"{game}: the script must interrupt a real partially lifted object.");
                FailIf(!native.LinkVulnerable() || player.NativeScriptLinkVulnerable != native.LinkVulnerable(),
                    $"{game}: full grounded Link visit must restore the native script gate despite the lift animation; collision={native[0xd024]:x2}, native={native.LinkVulnerable()}, clone={player.NativeScriptLinkVulnerable}.");

                void CompareChild(string stage)
                {
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["item"][6];
                    var fields = slot.fields;
                    FailIf(!slot.occupied.GetValueOrDefault() || native[0xdc00] == 0 ||
                        Convert.ToInt32(fields["state"]) != native[0xdc04] ||
                        Convert.ToInt32(fields["x_fixed"]) != native.Word(0xdc0c) ||
                        Convert.ToInt32(fields["y_fixed"]) != native.Word(0xdc0a) ||
                        Convert.ToInt32(fields["z_fixed"]) != unchecked((short)native.Word(0xdc0e)),
                        $"{game}: {stage} must preserve the native child state and XYZ, clone={System.Text.Json.JsonSerializer.Serialize(fields)} native={native[0xdc04]}/{native.Word(0xdc0c)}/{native.Word(0xdc0a)}/{unchecked((short)native.Word(0xdc0e))}.");
                }

                CompareChild("before drop");
                memory.SetField("wDisabledObjects", 0x21); native[0xcc8a] = 0x21;
                player.DropHeldItemsForScript(); player.ClearNativeItemParents();
                native.DropHeldItem(); native.ClearItemParents();
                CompareChild("same script visit");
                FailIf(bracelet.LiftedObject is not { NativeDropPending: true } || native[0xdc05] != 3 ||
                    memory.ReadWramByte(0xd200) != native[0xd200] || native[0xd200] != 0,
                    $"{game}: dropLinkHeldItem marks state-two/substate-three and clears the parent before the next item visit.");
                Step(fullLink: true);
                CompareChild("next item visit");
                FailIf(bracelet.LiftedObject is not { Thrown: true } || native[0xdc04] != 3,
                    $"{game}: the native item visit must start the drop, not the initiating script.");

                // Both full object retirement (e.g. Ages timewarp dissolve)
                // and the physical-item-only clear must delete the reserved C child.
                native.ClearPhysicalItemSlots();
                if (batched) session.Entities.Clear();
                else session.Entities.ClearPhysicalPlayerItems();
                var cleared = TasObjectSlots.Capture(session, player, true).Slots["item"][6];
                FailIf(native[0xdc00] != 0 || cleared.occupied != false ||
                    bracelet.LiftedObject is not null || bracelet.State != BraceletState.Idle,
                    $"{game}: clearItems must delete the airborne reserved Bracelet child without an impact.");
            });
    }
}
