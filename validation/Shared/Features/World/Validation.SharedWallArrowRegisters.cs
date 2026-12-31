
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedWallArrowRegistersRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        WithGameplayCheckpoint(game, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var player = root._scene.Player;
            foreach (int direction in new[] { 0, 1, 2, 3 })
            {
                world.Clear();
                var position = new Vector2(72, 72);
                player.WarpTo(position);
                // Stage the shared source handler without adding any Seasons
                // room placements. The original routines' tables are equal.
                var record = new RoomObjectRecord(rooms.ActiveGroup, rooms.CurrentRoom.Id, 0,
                    RoomObjectKind.ReservingPart, PartId.WallArrowShooter, direction, 0, 1, 72, 72, 0x44, 0);
                var shooter = new WallArrowShooterRoomEntity(record, world.TryCreateWallArrow);
                world.PartSlots.Bind(shooter, 0);
                world.AddEntity(shooter);
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.PolsVoice);
                native[0xcd00] = 1;
                const int address = 0xd0c0;
                native[address] = 1;
                native[address + 1] = PartId.WallArrowShooter;
                native[address + 2] = (byte)direction;
                native[address + 11] = 72;
                native[address + 13] = 72;
                // Fill the other native pages with initialized wall-arrow
                // handlers whose long counters never expire in this fixture.
                for (int i = 1; i < 16; i++)
                {
                    var blocker = new EnemyAiSlotReservation();
                    world.PartSlots.Bind(blocker, i);
                    world.AddEntity(blocker);
                    int at = address + i * 0x100;
                    native[at] = 1; native[at + 1] = PartId.WallArrowShooter;
                    native[at + 4] = 1; native[at + 6] = 255; native[at + 0x29] = 0x40;
                }
                for (int visit = 0; visit < 68; visit++)
                {
                    shooter.UpdateFrame(new RoomEntityFrame(player, visit, false), []);
                    native.AdvanceParts();
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["part"][0];
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("counter1", 6), ("angle", 9)
                    })
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[address + offset],
                            $"{game}: shared wall shooter direction{direction} update{visit} actual {field} differs.");
                    FailIf(shooter.Visible != ((native[address + 0x1a] & 0x80) != 0) ||
                        shooter.Position != new Vector2(native.Word(address + 12), native.Word(address + 10)) / 256,
                        $"{game}: wall shooter must remain invisible at its physical source position.");
                }
            }
        });
    }
}
