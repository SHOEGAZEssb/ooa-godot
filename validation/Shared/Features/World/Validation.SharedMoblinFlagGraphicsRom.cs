namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMoblinFlagGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x09);
                else root._seasonsGameplay!.DebugTravel(0, 0x4b);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                int id = ages ? 0x80 : 0x74, subid = ages ? 1 : 0x0c;
                var position = ages ? new Vector2(0x5e,0x18) : new Vector2(0x4f,0x70);
                int cursor = ages ? 0xcc06 : 0xcc05, headers = cursor + 2;
                byte header = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(id, subid);
                foreach (bool destroyed in new[] { false, true })
                {
                    world.Clear();
                    world.ObjectGraphics.ClearResidentHeaders();
                    rooms.RuntimeState.SetWramByte(cursor,0);
                    if (ages) rooms.SaveData.SetGlobalFlag(AgesGlobalFlag.MoblinsKeepDestroyed,destroyed);
                    else rooms.SaveData.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed,destroyed);
                    var flag = new CommonRoomEntityFactory(world).CreateMoblinFlag(position,subid,0,() => destroyed);
                    world.AddEntity(flag);
                    var native = new BraceletRom(rooms.CurrentRoom, link.PrecisePosition, ObjectDirection.Down, 0xff, game:game);
                    native.LoadSave(rooms.SaveData);
                    native[0xcd00] = 1;
                    native[cursor] = 0;
                    for (int i=0;i<16;i++) native[headers+i]=0;
                    const int at = 0xd240;
                    native[at]=1; native[at+1]=(byte)id; native[at+2]=(byte)subid;
                    native.Word(at+10,(int)position.Y*256); native.Word(at+12,(int)position.X*256);
                    FailIf(flag.Visible || world.InteractionSlots.IndexOf(flag)!=2, $"{game}: flag must reserve its state-zero slot.");
                    using var pass = world.RunTimeWarpSource(link, interactionsDisabled:false, enemiesDisabled:false);
                    var transfers = new List<byte>();
                    while (pass.MoveNext()) transfers.Add(pass.Current);
                    native.AdvanceInteractions(world.FrameCounter);
                    bool loaded = Enumerable.Range(0,8).Any(slot => native[headers+slot*2]==header);
                    bool cloneLoaded = Enumerable.Range(0,8).Any(slot => rooms.RuntimeState.ReadWramByte(headers+slot*2)==header);
                    FailIf(loaded!=cloneLoaded || transfers.Count!=(loaded?1:0) ||
                          transfers.Any(value=>value!=header) || flag.Finished!=(native[at]==0),
                          $"{game} destroyed={destroyed}: native header {header:x2} resident={loaded}, clone={cloneLoaded}, transfers={string.Join(',',transfers)}, finished={flag.Finished}/{native[at]==0}.");
                }
            });
    }
}
