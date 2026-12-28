namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedRestrictedObjectPassRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                world.Clear();
                player.WarpTo(new(72, 72));
                var pegasus = ((PlayerWorld)player.World).Satchel.Pegasus;
                world.RequestPegasusDust(pegasus, signal: false);
                var dust = world.ReservedPegasusDust!;
                var mark = (ExclamationMarkRoomEntity)world.TryCreateExclamation(new(72, 64), 30)!;
                int page = 0xd040 + world.InteractionSlots.RequireIndex(mark) * 256;
                // Initialized INTERAC $9f: the animation counter does not expire
                // during these visits, isolating its real lifetime counter.
                mark.UpdateFrame(new RoomEntityFrame(player, 0, false, null), new List<RoomEntitySpawn>());
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                native[0xcd00] = 1;
                native[0xdf00] = 3; native[0xdf01] = 0x1a;
                native[page] = 0x81; native[page + 1] = 0x9f;
                native[page + 4] = 1; native[page + 6] = 30;
                native[page + 0x20] = 0x7f;
                for (int tick = 0; tick < 5; tick++)
                {
                    native.Call(ages ? 0x34f9 : 0x3420, bank: 0);
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player, interactionsOnly: true);
                    FailIf(pass.MoveNext(), $"{game}: initialized interaction must not request cold graphics.");
                    FailIf(mark.Counter != native[page + 6] || mark.Counter != 29 - tick ||
                        dust.Substate != native[0xdf05] || dust.NativeCounter != native[0xdf06] ||
                        dust.Visible != ((native[0xdf1a] & 0x80) != 0),
                        $"{game}: native restricted object pass must visit interactions without advancing reserved ITEM F.");
                }
            });
    }
}
