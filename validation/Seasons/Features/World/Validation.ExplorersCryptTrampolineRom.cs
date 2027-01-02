namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptTrampolineRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, root =>
        {
            var session = root._seasonsGameplay!;
            var rooms = session.Rooms;
            var player = session.Link;
            var visual = DungeonInteractionVisual.LoadStandalone(rooms.AssetRoot, "trampoline");
            var native = new LinkCollisionRom(game: OracleGame.Seasons);
            native[0xffac] = 0x40; // hActiveObjectType: interaction caller
            var expectedModes = new HashSet<int>();
            foreach (var (group, id, subId) in new (int, int, int)[]
            {
                (4,0x3e,0),(4,0x3f,0),(4,0x43,0),(4,0xb4,0),(4,0xc1,0),(4,0xc2,0),(4,0xd3,0),
                (5,0x37,0),(5,0x38,1),(5,0x3a,1),(5,0x45,0),(5,0x49,0),(5,0x4d,0),(5,0x35,0)
            })
            {
                var room = rooms.GetRoom(group,id);
                var instruction = new NativeObjectInstruction(0,0,2,false,0,0x7c,subId,0,0,0,0,0,0,
                    "Seasons native trampoline ceiling fixture");
                var trampoline = new TrampolineRoomEntity(instruction,room,session,visual);
                try
                {
                    native[0xcc49] = (byte)group;
                    native[0xcc4c] = (byte)id;
                    native[0xd042] = (byte)subId;
                    for (int y=0;y<room.HeightInTiles;y++)
                    for (int x=0;x<room.WidthInTiles;x++)
                    {
                        native[0xd04b] = (byte)(y*16+8);
                        native[0xd04d] = (byte)(x*16+8);
                        native.Call(0x5efb, bank:0x15, objectPage:0xd0, objectOffset:0x40);
                        int packed = y*16+x;
                        expectedModes.Add(native[0xcc6b]);
                        FailIf(native[0xcc6a] != 9 || trampoline.BounceMode(packed) != native[0xcc6b],
                            $"Seasons {group:x}:{id:x2} trampoline {subId:x2}, tile {packed:x2}: source bounce mode {native[0xcc6b]:x2}/port {trampoline.BounceMode(packed):x2}; force state {native[0xcc6a]:x2}.");
                    }
                }
                finally { trampoline.Free(); }
            }
            FailIf(!expectedModes.SetEquals(new[]{0,1,3,0x80,0x82}),
                "Original ceiling mask cases must include clear, blocked, missing and both two-floor modes.");
            foreach (byte mode in new byte[]{0x80,0x82})
            {
                // In the original warp arrival, state $06:$00 becomes
                // state $09:$00 directly, preserving the rotated mode.
                native[0xd004]=6; native[0xd005]=0; native[0xcc6b]=mode;
                native.Call(0x4b8b, bank:5, objectOffset:5);
                player.WarpTo(new(72,88));
                rooms.RuntimeState.SetField("wcc50",mode);
                FailIf(!player.ResumeTrampolineFromArrival() || player.NativeDispatchState!=native[0xd004] ||
                    player.NativeDispatchSubstate(9)!=native[0xd005] || rooms.RuntimeState.ReadField("wcc50")!=native[0xcc6b],
                    $"Two-floor trampoline arrival mode {mode:x2}: state {player.NativeDispatchState}/{native[0xd004]}, substate {player.NativeDispatchSubstate(9)}/{native[0xd005]}, parameter {rooms.RuntimeState.ReadField("wcc50"):x2}/{native[0xcc6b]:x2}.");
            }
        });
    }
}
