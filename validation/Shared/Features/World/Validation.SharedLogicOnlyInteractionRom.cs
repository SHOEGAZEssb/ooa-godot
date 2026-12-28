namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedLogicOnlyInteractionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                var session = root._gameplaySession!;
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                int active = ages ? 0xffaf : 0xffad;
                native[active - 1] = 0x40; native[active] = 0xdf;
                const int slot = 0xdf40;
                native[slot] = 1; native[slot + 1] = 0x20;
                native[slot + 2] = ages ? (byte)0 : (byte)1; // wait for an unopened dungeon trigger.
                native[ages ? 0xcc39 : 0xcc55] = 0;
                native[ages ? 0xcca0 : 0xccba] = 0;
                native[0xcd00] = 1;
                native.Call(ages ? 0x4bef : 0x52d4, bank: 8, objectPage: 0xdf, objectOffset: 0x40);
                var npc = NpcCharacter.CreateLogicOnly(4, 0, 0x20, native[slot + 2], new(64, 48), session.Rooms.AssetRoot);
                try
                {
                    var actor = new NativeNpcRoomEntity(npc, session.Rooms.RuntimeState, root._scene.Player, _ => "", _ => "");
                    actor.BindNativeInteractionSlot(15);
                    actor.WriteByte(0x44, 1); // same initialized script-wait state as the native routine
                    FailIf(native[slot] == 0 || native[slot + 4] != 1 ||
                        !npc.Active || npc.Visible || npc.NativeDrawFlags != native[slot + 0x1a] ||
                        npc.CurrentAnimationCounter != native[slot + 0x20] ||
                        npc.CurrentAnimationParameter != native[slot + 0x21] ||
                        npc.CurrentAnimationTextureSize != Vector2I.Zero,
                        $"{game}: background controller must own an active slot without a sprite or animation.");
                    bool rejected = false;
                    try { npc.SetScriptVisible(true); }
                    catch (InvalidOperationException) { rejected = true; }
                    FailIf(!rejected, $"{game}: a logic-only controller must reject accidental sprite publication.");
                }
                finally { npc.Free(); }
            });
    }
}
