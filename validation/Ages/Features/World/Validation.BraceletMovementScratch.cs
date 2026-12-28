using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{

    [Godot.IgnoreMember]
    private void ValidateBraceletMovementScratch()
    {
        foreach (bool batch in new[] { false, true })
        foreach (bool dropped in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0xa8);
            _entities.Clear();
            _player.ApplicationUpdateOwned = true;
            _inventory.GiveTreasure(TreasureId.Bracelet, 1);
            _inventory.EquipA(TreasureId.Bracelet);
            for (int y = 48; y <= 112; y += 16)
            for (int x = 96; x <= 128; x += 16)
                _currentRoom.SetPositionTileAndCollision(new(x, y), 0xa0, 0, 0);
            _currentRoom.SetPositionTileAndCollision(new(120, 88), 0x10, 15, 0);
            _player.WarpTo(new(120, 106));
            _player.Face(Vector2I.Up);
            // approach the pot on clear floor, then pull and lift normally.
            for (int step = 0; step < 16 && !RoomCollision.HasFullWall(_runtimeState.ReadWramByte(0xd033), Vector2I.Up); step++)
                StepGameplayUpdates(1, Vector2.Up, batched: batch);
            FailIf(!RoomCollision.HasFullWall(_runtimeState.ReadWramByte(0xd033), Vector2I.Up),
                "The staged pot must publish its upper edge before the Bracelet input.");
            StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"], batch);
            StepGameplayUpdates(11, Vector2.Down, ["attack"], batched: batch);
            StepGameplayUpdates(13, Vector2.Zero, batched: batch);
            FailIf(_bracelet.State != BraceletState.Holding || _bracelet.LiftedObject is null,
                $"Bracelet scratch fixture must lift the real pot through input: {_bracelet.State} at {_player.Position}.");
            byte[] expected = dropped ? [0xff, 0xa5, 0xa5, 0xa5] : [0x80, 0xfe, 0, 0];
            for (int i = 0; i < 4; i++) _runtimeState.SetWramByte(0xcec0 + i, i == 0 ? (byte)0xff : (byte)0xa5);
            int observations = 0;
            var observer = new ItemPhaseValidationEntity(() =>
            {
                for (int i = 0; i < 4; i++)
                    FailIf(_runtimeState.ReadWramByte(0xcec0 + i) != expected[i],
                        $"ITEM$16 dropped={dropped}: scratch ${0xcec0 + i:x4} differs after the thrown item update.");
                observations++;
            });
            _entities.EnemySlots.Bind(observer, 0);
            _entities.AddEntity(observer);
            StepGameplayUpdates(1, dropped ? Vector2.Zero : Vector2.Up, ["attack"], ["attack"], batch);
            var item = _bracelet.LiftedObject!;
            FailIf(item is not { Thrown: true }, "Bracelet input must release the lifted tile.");
            Vector2 before = item.GroundPosition;
            StepGameplayUpdates(2, Vector2.Zero, batched: batch);
            FailIf(observations != 3 || item.GroundPosition != before + (dropped ? Vector2.Zero : new Vector2(0, -3)),
                "Thrown tiles must execute SPEED_180 each update; angle-$ff drops must preserve scratch.");
        }
        ReinitializeGameplayForValidation();
    }
}
