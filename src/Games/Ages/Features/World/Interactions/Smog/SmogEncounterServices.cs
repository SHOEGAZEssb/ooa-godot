
namespace Oracles;

// Every callback reaches a live world owner; the adapter reads Link's
// native-state gates directly from the active Player owner.
internal sealed record SmogEncounterServices(
    Func<int> RoomFlags, Func<bool> EntryBusy, Func<int> EnemyCount,
    Action LockLinkAndMenu, Action EnableLinkCollisionsAndMenu,
    Action<bool> SetResetFlag, Action<SmogEnemySpawn> Spawn,
    Action<Vector2I> Puff, Func<int,byte> Collision, Func<Vector2I,byte> Tile,
    Func<int,int,bool> SetTile, Action<int> MergeClouds,
    Action PlayResetSound, Action DecrementEnemyCount)
{
    internal static SmogEncounterServices Bind(RoomEntityManager owner, RoomSession rooms,
        OracleRoomData room, Func<SmogEnemySpawn,IRoomEntity> createEnemy)
    {
        if (owner.SaveData is not { } save || !ReferenceEquals(rooms.CurrentRoom,room))
            throw new NotSupportedException("INTERAC$33 requires the active room session and save-byte owner.");
        int group = rooms.ActiveGroup;
        return new(
            () => save.GetRoomFlags(group,room.Id),
            () => owner.BossEntrySignal != 0,() => owner.RoomEnemyCount,
            owner.LockSmogLinkAndMenu,owner.EnableLinkCollisionsAndMenu,
            enabled => save.SetRoomFlag(group,room.Id,OracleSaveData.RoomFlag40,enabled),
            spawn => SpawnControllerEnemy(owner,spawn,() => createEnemy(spawn),merged:false),
            position => { owner.TryCreatePuzzlePuff(position); },
            packed => room.GetTerrainInfo(new Vector2((packed & 15)*16+8,(packed >> 4)*16+8)).Collision,
            position => room.GetTerrainInfo(position).Tile,
            (packed,tile) =>
            {
                if (!ReferenceEquals(rooms.CurrentRoom,room))
                    throw new InvalidOperationException("INTERAC$33 attempted a tile write after its room was replaced.");
                bool accepted = rooms.TrySetTile((byte)packed,(byte)tile);
                if (accepted) owner.OnRoomTileChanged();
                return accepted;
            },
            owner.MergeSmogClouds,() => owner.OnSoundRequested(SoundId.SndSplash),owner.ReleaseSmogSentinelCount);
    }

    internal static void SpawnControllerEnemy(RoomEntityManager owner, SmogEnemySpawn spawn,
        Func<IRoomEntity> createEnemy, bool merged)
    {
        if (owner.TryAllocateEnemy(_ => createEnemy()) is not null) return;
        // INTERAC$33 writes through HL=$e080 after failure; ID/subid/var03
        // alias sound channel volumes3/5/6. Keep their publication order.
        owner.WriteNativeChannelVolume(3, 0x7c);
        owner.WriteNativeChannelVolume(5, (byte)spawn.SubId);
        owner.WriteNativeChannelVolume(6, (byte)spawn.Phase);
        if (merged) owner.RuntimeState.SetWramByte(0xc087, 5);
        owner.RuntimeState.SetWramByte(0xc088, (byte)spawn.Direction);
        owner.RuntimeState.SetWramByte(0xc08b, (byte)(int)spawn.Position.Y);
        owner.RuntimeState.SetWramByte(0xc08d, (byte)(int)spawn.Position.X);
    }
}
