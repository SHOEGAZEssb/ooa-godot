
namespace Oracles;

internal sealed class SmogRoomEnvironment(RoomEntityManager owner, OracleRoomData room,
    RoomSession? rooms, string introText, Func<SmogEnemySpawn,IRoomEntity> createEnemy)
{
    private readonly int _group = rooms?.ActiveGroup ?? 0;
    internal bool Frozen() => owner.IsTextActive() || owner.RoomEntityFreezeActive();
    internal bool TextActive() => owner.IsTextActive();
    internal int RoomFlags() => owner.SaveData?.HasRoomFlag(_group,room.Id,OracleSaveData.RoomFlag40) == true ? 0x40 : 0;
    internal int EnemyCount() => owner.RoomEnemyCount;
    internal int NextRandom() => owner.Random.Next().Value;
    internal int FrameCounter() => owner.FrameCounter;
    internal int InitializeBossRoom() => owner.InitializeBossRoomWithResult();
    internal bool CreatePuff(Vector2 position) => owner.TryCreatePuzzlePuff(position);
    internal bool PartSlotAvailable() => owner.PartSlotAvailable;
    internal void WriteInteractionCounter(int slot,int value) => owner.InteractionSlots.WriteCounter2(slot,value);
    internal void DisableLinkCollisionsAndMenu() => owner.DisableLinkCollisionsAndMenu();
    internal void RestoreRoomMusic() => owner.OnRoomMusicRequested(_group,room.Id);
    internal void ShowText(int id,Vector2 position) => owner.OnRoomEntityDialogueRequested(id,introText,position);

    internal byte Collision(int packed)
    {
        int x = packed & 15, y = packed >> 4;
        if (x < room.WidthInTiles && y < room.HeightInTiles)
            return room.GetTerrainInfo(new Vector2(x * 16 + 8,y * 16 + 8)).Collision;
        // bank0 loadRoomCollisions blanks only these native perimeter rows
        // and columns. Other bytes outside the room are not modeled RAM.
        if (y == 15 || y == room.HeightInTiles ||
            y < 11 && (x == 15 || room.WidthInTiles == 10 && x == 10)) return 0xff;
        throw new NotSupportedException($"smog.s collision read at packed${packed:x2} requires unrepresented off-room WRAM.");
    }

    internal void BeginBoss()
    {
        // enemyBoss_beginBoss releases the controller's Link/menu lock only.
        if (owner.RoomEntityFreezeActive()) throw new NotSupportedException("Smog enemyBoss_beginBoss cannot clear an unrelated broad wDisabledObjects owner.");
        owner.ReleaseSmogLinkAndMenu();
        owner.OnSoundRequested(SoundId.MusBoss);
    }

    internal void SpawnEnemy(SmogEnemySpawn child)
    {
        if (owner.TryAllocateEnemy(_ => createEnemy(child)) is not null) return;
        // smog.s intro ignores getFreeEnemySlot failure (HL=$e080).
        owner.WriteNativeChannelVolume(3, 0x7c);
        owner.WriteNativeChannelVolume(4, (byte)child.SubId);
        owner.RuntimeState.SetWramByte(0xc08b, (byte)(int)child.Position.Y);
        owner.RuntimeState.SetWramByte(0xc08d, (byte)(int)child.Position.X);
        owner.RuntimeState.SetWramByte(0xc08f, 0);
    }

    internal void SetTile(int packed,int tile)
    {
        if (rooms is null || !ReferenceEquals(rooms.CurrentRoom,room))
            throw new NotSupportedException("smog.s setTile requires the active room's native changed-tile queue.");
        // Large-cloud initialization ignores setTile's failure result.
        if (rooms.TrySetTile((byte)packed,(byte)tile)) owner.OnRoomTileChanged();
    }

    internal void WriteFailedProjectile(Vector2 position,int subid)
    {
        // Failed getFreePartSlot leaves HL=$e0c0, echoing the main stack;
        // no PART or related-object link is created on Smog's gameplay stack.
        if (subid != 0)
            owner.RuntimeState.SetWramByte(0xc0c2, (byte)(owner.RuntimeState.ReadWramByte(0xc0c2) + 1));
        owner.RuntimeState.SetWramByte(0xc0cb, (byte)(int)position.Y);
        owner.RuntimeState.SetWramByte(0xc0cd, (byte)(int)position.X);
        owner.RuntimeState.SetWramByte(0xc0cf, 0);
    }
}

internal sealed record SmogEnemySpawn(Vector2 Position, int SubId, int Phase = 0, int Direction = 0) : RoomEntitySpawn;
