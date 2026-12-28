namespace Oracles;

public sealed partial class ValidationRoot
{
    private sealed class FollowingLinkProbe(NpcCharacter npc, OracleRuntimeState memory, Player player)
        : NativeNpcRoomEntity(npc, memory, player, _ => "", _ => ""), INativeLinkFollower
    {
        private readonly LinkWalkPath _path = new();
        internal void RestorePath(Player link)
        {
            var runtime = link.Inventory.RuntimeState;
            runtime.SetField("wFollowingLinkObjectType", 0x40);
            runtime.SetField("wFollowingLinkObject", Npc.NativeState!.Page);
            _path.Reset(link.FacingVector, link.PrecisePosition);
            Npc.Position = OracleObjectMath.ToPixelPosition(link.PrecisePosition);
            runtime.SetField("wLinkPathIndex", 0);
        }
        public void UpdateFollowingLink(Player link)
        {
            if (!_path.Advance(link.FacingVector, link.PrecisePosition, out var previous)) return;
            link.Inventory.RuntimeState.SetField("wLinkPathIndex", (byte)_path.Index);
            Npc.Position = previous.Position;
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedFollowingLinkTailRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var room = session.Rooms.CurrentRoom;
                var memory = session.Rooms.RuntimeState;
                var player = root._scene.Player;
                world.Clear();
                player.WarpTo(new(72, 72));
                player.Face(Vector2I.Up);
                var npc = NpcCharacter.CreateLogicOnly(room.Group, room.Id, 0x31, 1, player.Position, room.AssetRoot);
                var actor = new FollowingLinkProbe(npc, memory, player);
                world.AddEntity(actor);
                actor.RestorePath(player);
                var native = new DialogueRom(session.Rooms.SaveData);
                int path = game == OracleGame.Ages ? 0xcce6 : 0xccfc;
                native[path] = 0x80; native[path + 1] = 0x40; native[path + 2] = 0xd1;
                native.UpdateLinkFollower(player);
                // An interaction and the boundary pass can modify Link's position
                // in the same visit. Only the final pose enters the walk history.
                for (int i = 0; i < 36; i++)
                {
                    var pose = new Vector2(72 + i / 2, 72 - i / 3);
                    player.SetScriptedPosition(pose + Vector2.Up);
                    player.SetScriptedPosition(pose);
                    if (i == 9) player.Face(Vector2I.Right);
                    world.UpdateNativeFollowingLinkObject(player);
                    var expected = native.UpdateLinkFollower(player);
                    FailIf(npc.Position != expected.Position || memory.ReadField("wLinkPathIndex") != expected.Index,
                        $"{game}: native follower tail must consume the final pose at update {i}; {npc.Position}/{expected.Position}.");
                }
                memory.SetField("wFollowingLinkObject", 0);
                var frozen = npc.Position;
                player.SetScriptedPosition(player.Position + Vector2.Right * 10);
                world.UpdateNativeFollowingLinkObject(player);
                FailIf(npc.Position != frozen, $"{game}: retired native follower must not consume another path entry.");
            });
    }
}
