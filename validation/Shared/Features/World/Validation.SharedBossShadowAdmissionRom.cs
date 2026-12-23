namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedBossShadowAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        WithGameplayCheckpoint(game, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var world = session.Entities;
            var player = root._scene.Player;
            world.Clear();
            // stage the parent reference, then use the real shared part allocator
            // and scrolling update pass, as an incoming boss does.
            var position = new Vector2(120, 40);
            foreach (int z in new[] { 0, -32 })
            {
                world.Clear();
                var native = SharedNativeEnemyReference(session.Rooms, player, EnemyId.PolsVoice);
                native.BeginScroll();
                const int parent = 0xd080;
                native[parent] = 0x11;
                native[parent + 1] = EnemyId.PolsVoice;
                native[parent + 11] = (byte)position.Y;
                native[parent + 13] = (byte)position.X;
                native[parent + 15] = unchecked((byte)z);
                FailIf(!world.TryCreatePart(new BossShadowSpawn(() => position, () => z, () => true, 2, 8)),
                    $"{game}: native shadow allocation failed.");
                var adapter = world.EntityAdapters<BossShadowRoomEntity>().Single();
                var shadow = (BossShadowEffect)adapter.Node;
                int at = 0xd0c0 + world.PartSlots.RequireIndex(adapter) * 0x100;
                native[at] = 1;
                native[at + 1] = PartId.Shadow;
                native[at + 2] = 2;
                native[at + 3] = 8;
                native.Word(at + 0x16, parent);
                void Compare()
                {
                    var xy = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                    FailIf(shadow.NativeState != native[at + 4] || shadow.Visible != ((native[at + 0x1a] & 0x80) != 0) || shadow.Position != xy,
                        $"{game} z={z}: shadow state/visible/position {shadow.NativeState}/{shadow.Visible}/{shadow.Position}, ROM {native[at + 4]}/${native[at + 0x1a]:x2}/{xy}.");
                }
                Compare();
                world.DispatchScrollingObjects(player);
                native.AdvanceParts();
                Compare();
            }
        });
    }
}
