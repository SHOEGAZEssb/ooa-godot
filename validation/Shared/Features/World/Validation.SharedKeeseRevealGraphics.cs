namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedKeeseRevealGraphics()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool walking in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                var ages = game == OracleGame.Ages;
                // Staged normal loadingRoom reveal into a ROM-authored Keese room.
                int target = ages ? 0x0a : 0x04;
                int cursor = ages ? 0xcc06 : 0xcc05;
                const int nextSlot = 6, headerStride = 2;
                int replacement = cursor + 2 + nextSlot * headerStride;
                var rom = new LinkCollisionRom(game: game);
                rom.Call(0x433a, bank: 0x3f, accumulator: EnemyId.Keese);
                byte header = rom[0xc200];
                FailIf(header == 0 || EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.Keese) != header,
                    $"{game}: a Keese uses its selected ROM's graphics header.");
                const byte unusedResidentHeader = 0x55;
                FailIf(header == unusedResidentHeader, $"{game}: fixture requires a different resident header.");

                int destinationPosition = walking ? 0xff : 0x55;
                int destinationMode = walking ? WarpDestinationTransition.EnterScreen : WarpDestinationTransition.Basic;
                var nativeDestination = new WarpDestinationRom(game);
                nativeDestination.Apply(rooms.ActiveGroup, rooms.CurrentDungeonIndex, 0x84, target, destinationPosition);
                session.Transitions.ApplyWarp(player,
                    new Warp(rooms.ActiveGroup, rooms.CurrentRoom.Id, -1, 0, WarpSourceTransition.Instant,
                        4, target, destinationPosition, 0, destinationMode));
                app.StepHostUpdates(2, Vector2.Zero, batched: batched);
                FailIf(rooms.ActiveGroup != 4 || rooms.CurrentRoom.Id != target ||
                    !session.Transitions.RoomLoadColumnRevealActive || session.ObjectPassSuspended,
                    $"{game}: loadingRoom must finish installing the Keese room before its first object pass.");
                FailIf(!session.Entities.Entities<KeeseCharacter>().Any(),
                    $"{game}: expected the selected dungeon room's real Keese placement.");
                FailIf(player.Visible != nativeDestination.LinkVisible || player.Visible,
                    $"{game}: the full dungeon arrival must leave Link hidden before its state-zero visit (walking={walking}).");
                FailIf(session.Entities.Entities<KeeseCharacter>().Any(keese => keese.Health != 0),
                    $"{game}: the allocated Keese slots must not publish health before their first visit.");
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Keese);
                if (ages) native[0xcc05] = 2;
                native.GeneratePlacementBuffer();
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(4,target));
                var physical = TasObjectSlots.Capture(session,player,true).Slots["enemy"];
                int checkedKeese=0;
                foreach(var (entity,index) in session.Entities.EnemySlots.OccupiedSlots())
                {
                    if(entity.Node is not KeeseCharacter keese)continue;
                    int at=0xd080+index*256;
                    FailIf(native[at+1]!=EnemyId.Keese||native[at+4]!=0||
                        !physical[index].fields.TryGetValue("stun_counter",out var counter)||Convert.ToInt32(counter)!=native[at+0x2e],
                        $"{game}: actual placed pre-init Keese stun countdown differs.");
                    checkedKeese++;
                }
                FailIf(checkedKeese==0,$"{game}: expected actual allocated Keese source pages.");
                for (int offset = 0; offset < 16; offset++)
                    memory.SetWramByte(cursor + 2 + offset, 0);
                memory.SetWramByte(cursor, nextSlot);
                memory.SetWramByte(replacement, unusedResidentHeader);

                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                byte playtime = rooms.SaveData.ReadField("wPlaytimeCounter");
                Vector2 position = player.PrecisePosition;
                FailIf(!player.Visible || !session.ObjectPassSuspended || memory.ReadWramByte(replacement) != header,
                    $"{game}: the first cold Keese must replace the unused resident header and yield during the reveal.");
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || rooms.SaveData.ReadField("wPlaytimeCounter") != playtime ||
                    player.PrecisePosition != position ||
                    !session.Entities.Entities<KeeseCharacter>().Any(bat => bat.Visible),
                    $"{game}: the Keese must resume its original update, with no second Link input or playtime tick.");
            });
    }
}
